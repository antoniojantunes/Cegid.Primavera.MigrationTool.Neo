using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Interstellar.MigrationTool.Services.Conformity
{
    /// <summary>Uma regra que marca objectos como "uso local" pelo nome e tipo.</summary>
    public class ConformityRule
    {
        public string[] Types { get; set; }
        public Regex Pattern { get; set; }
        public string PatternText { get; set; }
        public string Reason { get; set; }
    }

    /// <summary>
    /// Critérios de identificação dos objectos SQL de uso local, lidos de <c>conformidade.rules.json</c> (junto ao executável).
    /// O ficheiro é criado com valores por omissão na primeira execução e pode ser editado; os critérios definitivos estão
    /// por validar com a equipa (ver requisitos, secção 7).
    /// </summary>
    public class ConformityRules
    {
        public const string FileName = "conformidade.rules.json";

        /// <summary>BD de referência opcional: objectos que não existem nela são propostos (por omissão desmarcados).</summary>
        public string ReferenceDatabase { get; set; } = string.Empty;
        /// <summary>Usar os scripts de definição (DadosDef: ESTCOMUM.SQL e ESTFKS.SQL) como esquema standard de referência.</summary>
        public bool UseStandardScripts { get; set; } = true;
        public List<string> ReferenceScripts { get; } = new List<string> { "ESTCOMUM.SQL", "ESTFKS.SQL" };
        /// <summary>Descrição da referência usada (para o motivo mostrado ao utilizador).</summary>
        public string ReferenceLabel { get; set; } = string.Empty;
        public bool ReferenceDefaultSelected { get; set; }
        public List<ConformityRule> Rules { get; } = new List<ConformityRule>();
        // parte do standard, a ignorar na verificação: DASH_* (framework de dashboards, criado pela plataforma) e TDU_* (tabelas de utilizador).
        // Os campos CDU_* (campos de utilizador) também são standard; como a análise é ao nível dos objectos e não remove colunas, nunca são afectados.
        public List<Regex> Keep { get; } = new List<Regex>
        {
            new Regex("^DASH_", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
            new Regex("^TDU_", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        };
        public string FilePath { get; private set; }

        /// <summary>Junto ao executável; se não houver permissões de escrita, em %APPDATA%\InterstellarMigrationTool.</summary>
        public static string DefaultPath
        {
            get
            {
                var beside = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, FileName);
                if (File.Exists(beside)) return beside;
                try
                {
                    File.WriteAllText(beside, DefaultJson, new UTF8Encoding(true));
                    return beside;
                }
                catch (Exception)
                {
                    var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "InterstellarMigrationTool");
                    try { Directory.CreateDirectory(dir); } catch (Exception) { }
                    return Path.Combine(dir, FileName);
                }
            }
        }

        // ---- ficheiro por omissão -------------------------------------------------------------
        private static readonly string DefaultJson = @"{
  ""useStandardScripts"": true,
  ""referenceDatabase"": """",
  ""referenceDefaultSelected"": false,
  ""keep"": [""^DASH_"", ""^TDU_""],
  ""rules"": [
    { ""types"": [""TABLE""], ""pattern"": ""^tmp.*"", ""reason"": ""Tabela temporária / auxiliar local"" },
    { ""types"": [""TABLE""], ""pattern"": ""^_"", ""reason"": ""Tabela auxiliar local (prefixo _)"" },
    { ""types"": [""TABLE""], ""pattern"": ""(^|_)(bkp|backup|old|antigo|copia|copy)(_|\\d|$)"", ""reason"": ""Cópia de segurança / tabela antiga"" },
    { ""types"": [""PROCEDURE"", ""FUNCTION"", ""VIEW"", ""TRIGGER""], ""pattern"": ""^cbn_"", ""reason"": ""Objecto de personalização local (prefixo cbn_)"" },
    { ""types"": [""TABLE""], ""pattern"": ""^sysdiagrams$"", ""reason"": ""Diagramas do SQL Server Management Studio"" },
    { ""types"": [""PROCEDURE""], ""pattern"": ""^sp_(alter|create|drop|rename|upgrad|help)diagram"", ""reason"": ""Diagramas do SQL Server Management Studio"" },
    { ""types"": [""FUNCTION""], ""pattern"": ""^fn_diagramobjects$"", ""reason"": ""Diagramas do SQL Server Management Studio"" },
    { ""types"": [""PROCEDURE""], ""pattern"": ""^(Sql_testfk|Sqlrepair_)"", ""reason"": ""Utilitário SQL local de diagnóstico"" }
  ]
}";

        public static ConformityRules Load(string path = null)
        {
            path = path ?? DefaultPath;
            if (!File.Exists(path))
            {
                try { File.WriteAllText(path, DefaultJson, new UTF8Encoding(true)); }
                catch (Exception) { /* sem permissões de escrita: usa os valores por omissão em memória */ }
            }

            var json = File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : DefaultJson;
            var rules = Parse(json);
            rules.FilePath = File.Exists(path) ? path : null;
            return rules;
        }

        private static ConformityRules Parse(string json)
        {
            var result = new ConformityRules();
            var root = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json) ?? new Dictionary<string, object>();

            if (root.TryGetValue("useStandardScripts", out var useScripts) && useScripts is bool us) result.UseStandardScripts = us;
            if (root.TryGetValue("referenceScripts", out var scripts) && scripts is System.Collections.IEnumerable scriptList && !(scripts is string))
            {
                var list = scriptList.Cast<object>().Select(Convert.ToString).Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
                if (list.Count > 0) { result.ReferenceScripts.Clear(); result.ReferenceScripts.AddRange(list); }
            }
            if (root.TryGetValue("referenceDatabase", out var reference)) result.ReferenceDatabase = Convert.ToString(reference)?.Trim() ?? string.Empty;
            if (root.TryGetValue("referenceDefaultSelected", out var sel) && sel is bool b) result.ReferenceDefaultSelected = b;

            if (root.TryGetValue("keep", out var keep) && keep is System.Collections.IEnumerable keepList && !(keep is string))
                foreach (var k in keepList) result.Keep.Add(new Regex(Convert.ToString(k), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));

            if (root.TryGetValue("rules", out var rules) && rules is System.Collections.IEnumerable ruleList && !(rules is string))
            {
                foreach (var item in ruleList)
                {
                    if (!(item is Dictionary<string, object> r)) continue;
                    var types = r.TryGetValue("types", out var t) && t is System.Collections.IEnumerable tl && !(t is string)
                        ? tl.Cast<object>().Select(x => Convert.ToString(x).ToUpperInvariant()).ToArray()
                        : new string[0];
                    var pattern = r.TryGetValue("pattern", out var p) ? Convert.ToString(p) : null;
                    if (string.IsNullOrWhiteSpace(pattern) || types.Length == 0) continue;
                    result.Rules.Add(new ConformityRule
                    {
                        Types = types,
                        PatternText = pattern,
                        Pattern = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
                        Reason = r.TryGetValue("reason", out var why) ? Convert.ToString(why) : "Objecto de uso local",
                    });
                }
            }
            return result;
        }

        /// <summary>Devolve true (e o motivo) se o objecto corresponde a alguma regra e não está na lista "keep".</summary>
        public bool Matches(string objectType, string name, out string reason)
        {
            reason = null;
            if (Keep.Any(k => k.IsMatch(name))) return false;
            var rule = Rules.FirstOrDefault(r => r.Types.Contains(objectType) && r.Pattern.IsMatch(name));
            if (rule == null) return false;
            reason = rule.Reason;
            return true;
        }
    }
}
