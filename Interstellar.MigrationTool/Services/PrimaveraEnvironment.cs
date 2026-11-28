using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;

namespace Interstellar.MigrationTool.Services
{
    /// <summary>
    /// Descoberta da instalação Primavera v10 e resolução das suas assemblies.
    /// Esta classe NÃO referencia tipos Primavera, para poder ser usada antes de
    /// qualquer assembly Primavera ser carregada (ver <see cref="RegisterAssemblyResolver"/>).
    /// </summary>
    public static class PrimaveraEnvironment
    {
        private static bool _resolverRegistered;

        /// <summary>Pasta APL da instalação (PERCURSOSGV100 / PERCURSOSGE100 / PERCURSOSGP100).</summary>
        public static string InstallPath { get; } = DetectInstallPath();

        private static string DetectInstallPath()
        {
            foreach (var variable in new[] { "PERCURSOSGV100", "PERCURSOSGE100", "PERCURSOSGP100" })
            {
                var path = Environment.GetEnvironmentVariable(variable);
                if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path))
                    return path;
            }
            return @"C:\Program Files\PRIMAVERA\SG100\APL\";
        }

        /// <summary>Deve ser chamado no arranque, antes de qualquer tipo Primavera ser usado.</summary>
        public static void RegisterAssemblyResolver()
        {
            if (_resolverRegistered) return;
            _resolverRegistered = true;

            AppDomain.CurrentDomain.AssemblyResolve += (sender, args) =>
            {
                var name = new AssemblyName(args.Name);
                if (name.Name.EndsWith(".resources", StringComparison.OrdinalIgnoreCase)) return null;

                var file = Path.Combine(InstallPath, name.Name + ".dll");
                return File.Exists(file) ? Assembly.LoadFrom(file) : null;
            };
        }

        /// <summary>
        /// Linhas de produto e instâncias definidas em runtime.config
        /// (ex.: Evolution → Default; Executive → Default).
        /// </summary>
        public static IList<PrimaveraLineInfo> GetLines()
        {
            var lines = new List<PrimaveraLineInfo>();
            try
            {
                var file = Path.Combine(InstallPath, "runtime.config");
                if (File.Exists(file))
                {
                    var doc = XDocument.Load(file);
                    foreach (var platform in doc.Descendants("PlatformType"))
                    {
                        var name = (string)platform.Attribute("Name");
                        var instances = platform.Descendants("Instance")
                            .Select(i => (string)i.Attribute("Name"))
                            .Where(n => !string.IsNullOrWhiteSpace(n))
                            .Distinct()
                            .ToList();
                        if (!string.IsNullOrWhiteSpace(name) && instances.Count > 0)
                            lines.Add(new PrimaveraLineInfo(name, instances));
                    }
                }
            }
            catch (Exception)
            {
                // cai para o valor por omissão
            }

            if (lines.Count == 0)
                lines.Add(new PrimaveraLineInfo("Evolution", new List<string> { "Default" }));
            return lines;
        }
        /// <summary>
        /// Pasta de dados da linha/instância indicada, segundo o runtime.config (módulo com DataPath).
        /// Ex.: C:\Program Files\PRIMAVERA\SG100\DADOS\EV\
        /// </summary>
        public static string GetDataPath(string lineName, string instance)
        {
            try
            {
                var file = Path.Combine(InstallPath, "runtime.config");
                if (!File.Exists(file)) return null;

                var platform = XDocument.Load(file).Descendants("PlatformType")
                    .FirstOrDefault(p => string.Equals((string)p.Attribute("Name"), lineName, StringComparison.OrdinalIgnoreCase));
                var inst = platform?.Descendants("Instance")
                    .FirstOrDefault(i => string.Equals((string)i.Attribute("Name"), instance, StringComparison.OrdinalIgnoreCase));
                return inst?.Descendants("DataPath").Select(d => (d.Value ?? string.Empty).Trim())
                    .FirstOrDefault(v => v.Length > 0);
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static string GetVersionLabel()
        {
            try
            {
                var file = Path.Combine(InstallPath, "StdPlatBS100.dll");
                if (File.Exists(file))
                    return "Primavera v" + FileVersionInfo.GetVersionInfo(file).FileVersion;
            }
            catch (Exception)
            {
            }
            return "Primavera v10";
        }
    }

    public class PrimaveraLineInfo
    {
        public PrimaveraLineInfo(string name, IList<string> instances)
        {
            Name = name;
            Instances = instances;
        }

        public string Name { get; }
        public IList<string> Instances { get; }

        /// <summary>Valor de EnumTipoPlataforma correspondente ao nome da linha em runtime.config.</summary>
        public PrimaveraLine Line
        {
            get
            {
                switch (Name)
                {
                    case "Executive": return PrimaveraLine.Executive;
                    case "Professional": return PrimaveraLine.Professional;
                    default: return PrimaveraLine.Evolution;
                }
            }
        }

        public override string ToString() => Name;
    }
}