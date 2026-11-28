using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Interstellar.MigrationTool.Services.Conformity
{
    /// <summary>Esquema standard lido dos scripts nesse momento (nada disto é guardado na aplicação).</summary>
    public class StandardSchemaInfo
    {
        /// <summary>Chaves "tipo|schema.nome" (minúsculas) dos objectos definidos nos scripts.</summary>
        public HashSet<string> Keys { get; set; }
        /// <summary>Versão indicada no cabeçalho dos scripts (ex.: 07.81169.0000.0000), se existir.</summary>
        public string Version { get; set; }
        /// <summary>Identifica o estado dos ficheiros lidos (nome, tamanho, data); muda quando os scripts mudam.</summary>
        public string Fingerprint { get; set; }
        public string Folder { get; set; }
        public IList<string> Files { get; set; }

        /// <summary>Texto para o utilizador: só a versão, sem indicar de que ficheiros vem.</summary>
        public string Description => string.IsNullOrEmpty(Version) ? string.Empty : "v" + Version;
    }

    /// <summary>
    /// Esquema standard das bases de dados de empresa, lido dos scripts de definição da instalação (pasta DadosDef, obtida
    /// pela API): ESTCOMUM.SQL (tabelas, views, procedures, funções) e ESTFKS.SQL (chaves estrangeiras e triggers).
    /// Os ficheiros são SEMPRE lidos da pasta, sem cache nem cópia: podem mudar com as actualizações e a comparação tem de
    /// ser feita com a versão mais recente.
    /// </summary>
    public static class StandardSchema
    {
        public static readonly string[] DefaultScripts = { "ESTCOMUM.SQL", "ESTFKS.SQL" };

        private static readonly Regex CreateRx = new Regex(
            @"^\s*CREATE\s+(TABLE|VIEW|PROC(?:EDURE)?|FUNCTION|TRIGGER)\s+(?:\[?(\w+)\]?\s*\.\s*)?\[?([^\s\[\]\(]+)\]?",
            RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        private static readonly Regex VersionRx = new Regex(@"@Versao\s*=\s*([0-9.]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static List<string> ExistingFiles(string folder, IEnumerable<string> scripts)
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return new List<string>();
            return (scripts ?? DefaultScripts).Select(s => Path.Combine(folder, s)).Where(File.Exists).ToList();
        }

        /// <summary>
        /// "Impressão digital" dos scripts (nome, tamanho e data de modificação), sem os ler. Permite saber se mudaram
        /// desde uma análise anterior. Devolve null se os scripts não existirem.
        /// </summary>
        public static string Fingerprint(string folder, IEnumerable<string> scripts = null)
        {
            var files = ExistingFiles(folder, scripts);
            if (files.Count == 0) return null;
            return string.Join("|", files.Select(f =>
            {
                var info = new FileInfo(f);
                return $"{info.Name}:{info.Length}:{info.LastWriteTimeUtc.Ticks}";
            }));
        }

        /// <summary>Lê os scripts da pasta (sempre do disco). Devolve null se não existirem.</summary>
        public static StandardSchemaInfo Load(string folder, IEnumerable<string> scripts = null)
        {
            var files = ExistingFiles(folder, scripts);
            if (files.Count == 0) return null;

            var keys = new HashSet<string>();
            string version = null;
            var encoding = Encoding.GetEncoding(1252); // os scripts não têm BOM e estão em Windows-1252
            var fingerprint = Fingerprint(folder, scripts);

            foreach (var file in files)
            {
                var text = File.ReadAllText(file, encoding);
                if (version == null)
                {
                    var v = VersionRx.Match(text.Length > 400 ? text.Substring(0, 400) : text);
                    if (v.Success) version = v.Groups[1].Value;
                }
                foreach (Match m in CreateRx.Matches(text))
                {
                    var type = m.Groups[1].Value.ToUpperInvariant();
                    if (type == "PROC") type = "PROCEDURE";
                    var schema = m.Groups[2].Success ? m.Groups[2].Value : "dbo";
                    keys.Add(ConformityScanner.Key(type, schema, m.Groups[3].Value));
                }
            }

            return new StandardSchemaInfo
            {
                Keys = keys,
                Version = version,
                Fingerprint = fingerprint,
                Folder = folder,
                Files = files.Select(Path.GetFileName).ToList(),
            };
        }
    }
}
