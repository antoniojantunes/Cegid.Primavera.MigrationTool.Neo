using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Interstellar.MigrationTool.Models;
using Interstellar.MigrationTool.Services.Conformity;

namespace Interstellar.MigrationTool.Services
{
    public class MigrationResult
    {
        public string Folder { get; set; }
        public bool Success { get; set; }
        public bool Cancelled { get; set; }
        public int Errors { get; set; }
        public int Warnings { get; set; }
        public long Bytes { get; set; }
    }

    /// <summary>
    /// Executa a migração para uma pasta de testes (simulação do upload para a cloud): backups das bases de dados,
    /// exportação de perfis/utilizadores, cópia dos reportes e dos anexos, e um manifest.json com tudo o que foi
    /// feito (incluindo o email a notificar quando a infraestrutura Cegid Neo concluir a passagem para a subscrição).
    /// </summary>
    public class MigrationRunner
    {
        public const string StepEmpresas = "empresas";
        public const string StepInstalacao = "instalacao";
        public const string StepUtilizadores = "utilizadores";
        public const string StepReportes = "reportes";
        public const string StepAnexos = "anexos";

        // ---- plano preparado na thread da interface (usa a plataforma Primavera) --------------
        private class CompanyPlan
        {
            public string Code, Name, Database, Connection;
            /// <summary>Objectos aprovados para remoção no passo de conformidade.</summary>
            public List<LocalObject> Remove = new List<LocalObject>();
        }

        private readonly MigrationSession _session;
        private readonly List<CompanyPlan> _companies = new List<CompanyPlan>();
        private string _priempreDb, _priempreConn, _reportsFolder, _masterConn;
        private readonly Dictionary<string, object> _conformityReport = new Dictionary<string, object>();

        private string _root;
        private int _errors, _warnings;
        private long _bytes;
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        private readonly Dictionary<string, object> _manifestArtifacts = new Dictionary<string, object>();

        public event Action<string> Log;
        /// <summary>(passo, percentagem 0-100, estado)</summary>
        public event Action<string, int, string> Progress;
        /// <summary>Percentagem global (0-100).</summary>
        public event Action<int> Overall;

        private readonly Dictionary<string, int> _stepWeights = new Dictionary<string, int>();
        private readonly Dictionary<string, int> _stepPercent = new Dictionary<string, int>();

        public MigrationRunner(MigrationSession session)
        {
            _session = session;
        }

        public static string DefaultFolder => @"C:\Temp\CegidNeoMigration";

        /// <summary>Resolve nomes de bases de dados e connection strings. Chamar na thread da interface.</summary>
        public void Prepare()
        {
            var erp = _session.Erp;
            if (!erp.IsConnected) throw new InvalidOperationException("Sem sessão Primavera activa.");

            // a conformidade tem de ter sido feita com os scripts DadosDef actuais (podem ter sido actualizados entretanto)
            var rules = _session.ConformityRules;
            if (rules != null && rules.UseStandardScripts && _session.Conformity.IsAnalysed)
            {
                var current = StandardSchema.Fingerprint(erp.DefinitionFolder, rules.ReferenceScripts);
                if (!string.Equals(current, _session.Conformity.ReferenceFingerprint, StringComparison.Ordinal))
                    throw new InvalidOperationException(
                        "O esquema standard de referência mudou desde a análise de conformidade. Volte ao passo \"Conformidade\" e analise novamente.");
            }

            _priempreDb = erp.PriempreDatabase;
            _priempreConn = erp.ConnectionStringOf(_priempreDb);
            _reportsFolder = erp.CustomReportsFolder;
            _masterConn = erp.ConnectionStringOf("master");

            foreach (var c in _session.Data.Companies.Where(c => c.IsSelected))
            {
                var db = erp.DatabaseOf(c.Code);
                _companies.Add(new CompanyPlan
                {
                    Code = c.Code, Name = c.Name, Database = db, Connection = erp.ConnectionStringOf(db),
                    Remove = _session.Conformity.For(c.Code).Where(o => o.Remove).ToList(),
                });
            }
        }

        public Task<MigrationResult> RunAsync(CancellationToken ct) => Task.Run(() => Run(ct), ct);

        // ================================================================================
        private MigrationResult Run(CancellationToken ct)
        {
            var result = new MigrationResult();
            bool dry = _session.DryRun;
            var sub = _session.SelectedSubscription;

            var folderName = $"{Sanitize(sub?.Name ?? "sem-subscricao")}_{DateTime.Now:yyyyMMdd_HHmmss}";
            _root = Path.Combine(_session.TargetFolder, folderName);
            result.Folder = _root;

            try
            {
                Info($"Sessão de migração iniciada — destino: {sub?.Name ?? "(nenhuma subscrição)"}");
                Info($"Pasta de testes: {_root}");
                Info($"Email a notificar no fim: {_session.NotificationEmail}");
                if (dry) Info("Modo de teste (dry-run) activo — nada será escrito no destino");
                else Directory.CreateDirectory(_root);

                var d = _session.Data;
                var weights = new Dictionary<string, int>
                {
                    [StepEmpresas] = Math.Max(1, _companies.Count) * 20,
                    [StepInstalacao] = 5,
                    [StepUtilizadores] = 2,
                    [StepReportes] = 2,
                    [StepAnexos] = 40,
                };
                foreach (var kv in weights) { _stepWeights[kv.Key] = kv.Value; _stepPercent[kv.Key] = 0; }

                CheckDiskSpace(dry);

                RunStep(StepEmpresas, ct, () => StepCompanies(ct, dry));
                RunStep(StepInstalacao, ct, () => StepInstallation(ct, dry));
                RunStep(StepUtilizadores, ct, () => StepUsers(dry));
                RunStep(StepReportes, ct, () => StepReports(dry));
                RunStep(StepAnexos, ct, () => StepAttachments(ct, dry));

                if (!dry) WriteManifest(dry);

                result.Success = _errors == 0;
                if (_errors == 0)
                    Ok(dry
                        ? "Simulação concluída (dry-run) — nada foi escrito."
                        : "Passagem para a pasta de testes concluída. Mais tarde este conteúdo seguirá por upload para a cloud.");
                else
                    Error($"Concluído com {_errors} erro(s). Reveja o registo.");
            }
            catch (OperationCanceledException)
            {
                result.Cancelled = true;
                Warn("Migração cancelada pelo utilizador. Os ficheiros já copiados ficam na pasta de testes.");
            }
            catch (Exception ex)
            {
                _errors++;
                Error("Migração interrompida: " + ex.Message);
            }

            result.Errors = _errors;
            result.Warnings = _warnings;
            result.Bytes = _bytes;
            return result;
        }

        private void RunStep(string key, CancellationToken ct, Action action)
        {
            ct.ThrowIfCancellationRequested();
            Progress?.Invoke(key, 0, "A decorrer…");
            try
            {
                action();
                SetStepPercent(key, 100, _stepHadItems.Contains(key) ? "Concluído" : "Sem itens");
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                _errors++;
                Error($"{key}: {ex.Message}");
                SetStepPercent(key, 100, "Com erros");
                if (!_session.IgnoreNonCriticalErrors) throw new InvalidOperationException($"Erro no passo \"{key}\": {ex.Message}");
            }
        }

        private readonly HashSet<string> _stepHadItems = new HashSet<string>();

        private void SetStepPercent(string key, int percent, string status)
        {
            _stepPercent[key] = percent;
            Progress?.Invoke(key, percent, status);
            double total = _stepWeights.Values.Sum();
            double done = _stepWeights.Sum(kv => kv.Value * (_stepPercent[kv.Key] / 100.0));
            Overall?.Invoke((int)Math.Round(done * 100 / total));
        }

        // ---- espaço em disco -----------------------------------------------------------------
        private void CheckDiskSpace(bool dry)
        {
            try
            {
                long anexos = _session.Data.Attachments.Sum(a => a.EffectiveSelectedBytes);
                var root = Path.GetPathRoot(Path.GetFullPath(_session.TargetFolder));
                var drive = new DriveInfo(root);
                Info($"Espaço livre em {drive.Name}: {SizeFormat.Format(drive.AvailableFreeSpace)} · anexos a copiar: {SizeFormat.Format(anexos)} " +
                     "(os backups das bases de dados são comprimidos)");
                if (!dry && drive.AvailableFreeSpace < anexos)
                    Warn("Espaço livre inferior ao tamanho dos anexos — a cópia pode falhar.");
            }
            catch (Exception)
            {
                // sem informação de disco (ex.: caminho de rede)
            }
        }

        // ---- 1. empresas ---------------------------------------------------------------------
        private void StepCompanies(CancellationToken ct, bool dry)
        {
            if (_companies.Count == 0) { Info("Empresas: nenhuma empresa seleccionada — ignorado"); return; }
            _stepHadItems.Add(StepEmpresas);

            var dir = Path.Combine(_root, "empresas");
            if (!dry) Directory.CreateDirectory(dir);
            var done = new List<object>();

            for (int i = 0; i < _companies.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var c = _companies[i];
                var file = Path.Combine(dir, Sanitize(c.Code) + ".bak");
                Info($"[{i + 1}/{_companies.Count}] Empresa {c.Code} ({c.Database})…");
                try
                {
                    if (c.Remove.Count > 0)
                    {
                        // conformidade: cópia de trabalho -> remoção -> backup final (RF-14, RF-19, RF-21)
                        long size = ConformCompany(c, file, dry, ct, done);
                        _bytes += size;
                    }
                    else if (!dry)
                    {
                        var sw = System.Diagnostics.Stopwatch.StartNew();
                        BackupDatabase(c.Connection, c.Database, file, ct);
                        long size = new FileInfo(file).Length;
                        _bytes += size;
                        Info($"{c.Code}: conformidade — nenhum objecto de uso local a remover");
                        Ok($"{c.Code}: backup concluído — {SizeFormat.Format(size)} em {Elapsed(sw)}");
                        if (_session.VerifyIntegrity)
                        {
                            VerifyBackup(c.Connection, file, ct);
                            Ok($"{c.Code}: integridade do backup verificada");
                        }
                        done.Add(new { codigo = c.Code, nome = c.Name, baseDados = c.Database, ficheiro = "empresas/" + Path.GetFileName(file), bytes = size });
                    }
                    else Info($"[dry-run] {c.Code}: seria criado {file}");
                }
                catch (OperationCanceledException) { throw; }
                catch (ConformityFailedException ex)
                {
                    // RF-18: esta BD não segue para o envio; as restantes continuam
                    _errors++;
                    Error($"{c.Code}: conformidade falhou — a base de dados NÃO será enviada. {ex.Message}");
                    try { if (File.Exists(file)) File.Delete(file); } catch (Exception) { }
                }
                catch (Exception ex)
                {
                    _errors++;
                    Error($"{c.Code}: {ex.Message}");
                    if (!_session.IgnoreNonCriticalErrors) throw;
                }
                SetStepPercent(StepEmpresas, (i + 1) * 100 / _companies.Count, "A decorrer…");
            }
            _manifestArtifacts[StepEmpresas] = done;
            if (_conformityReport.Count > 0) _manifestArtifacts["conformidade"] = _conformityReport;
        }

        private class ConformityFailedException : Exception
        {
            public ConformityFailedException(string message) : base(message) { }
        }

        /// <summary>
        /// Conformidade de uma empresa: backup da original -> restauro numa cópia de trabalho -> remoção dos objectos
        /// aprovados -> backup final da cópia (é este que segue). A BD de produção nunca é alterada.
        /// </summary>
        private long ConformCompany(CompanyPlan c, string finalFile, bool dry, CancellationToken ct, List<object> done)
        {
            var objects = c.Remove;
            Info($"{c.Code}: conformidade — {objects.Count} objectos a remover da cópia de trabalho");

            if (dry)
            {
                foreach (var o in objects) Info($"[dry-run] {c.Code}: seria removido {o.TypeLabel} {o.Schema}.{o.Name} — {o.Reason}");
                return 0;
            }

            var workDir = Path.Combine(_root, "_trabalho");
            Directory.CreateDirectory(workDir);
            var originalBackup = Path.Combine(workDir, Sanitize(c.Code) + "_original.bak");
            var work = ConformityEngine.WorkDatabaseName(c.Code);
            var workConn = new SqlConnectionStringBuilder(c.Connection) { InitialCatalog = work }.ConnectionString;
            var entries = new List<RemovalEntry>();
            bool workCreated = false;
            var sw = System.Diagnostics.Stopwatch.StartNew();

            try
            {
                Info($"{c.Code}: a criar a cópia de trabalho ({work})…");
                BackupDatabase(c.Connection, c.Database, originalBackup, ct);
                try
                {
                    workCreated = true; // mesmo que falhe a meio, tenta-se limpar
                    ConformityEngine.RestoreWorkCopy(_masterConn, originalBackup, work, ct);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { throw new ConformityFailedException("Não foi possível criar a cópia de trabalho: " + ex.Message); }
                Ok($"{c.Code}: cópia de trabalho criada");

                try
                {
                    ConformityEngine.Remove(workConn, objects, entries, line => Log?.Invoke(line.Replace("] ", $"] {c.Code}: ")), ct);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { throw new ConformityFailedException(ex.Message); }

                Ok($"{c.Code}: {entries.Count(e => e.Removed)} objectos removidos da cópia de trabalho");

                BackupDatabase(workConn, work, finalFile, ct);
                long size = new FileInfo(finalFile).Length;
                Ok($"{c.Code}: backup conformado concluído — {SizeFormat.Format(size)} em {Elapsed(sw)}");
                if (_session.VerifyIntegrity)
                {
                    VerifyBackup(c.Connection, finalFile, ct);
                    Ok($"{c.Code}: integridade do backup verificada");
                }

                done.Add(new
                {
                    codigo = c.Code, nome = c.Name, baseDados = c.Database, ficheiro = "empresas/" + Path.GetFileName(finalFile), bytes = size,
                    conformidade = new { objectosRemovidos = entries.Count(e => e.Removed) },
                });
                return size;
            }
            finally
            {
                WriteConformityLog(c, entries);
                if (workCreated)
                {
                    ConformityEngine.DropWorkCopy(_masterConn, work);
                    Info($"{c.Code}: cópia de trabalho eliminada");
                }
                try { if (File.Exists(originalBackup)) File.Delete(originalBackup); } catch (Exception) { }
            }
        }

        /// <summary>Registo por BD dos objectos removidos (RF-17): conformidade/&lt;empresa&gt;.json e .log.</summary>
        private void WriteConformityLog(CompanyPlan c, List<RemovalEntry> entries)
        {
            _conformityReport[c.Code] = new
            {
                aprovados = c.Remove.Count,
                removidos = entries.Count(e => e.Removed),
                falhados = entries.Count(e => !e.Removed),
                objectos = entries.Select(e => new { tipo = e.ObjectType, nome = e.Name, motivo = e.Reason, removido = e.Removed, erro = e.Error }).ToList(),
            };
            try
            {
                var dir = Path.Combine(_root, "conformidade");
                Directory.CreateDirectory(dir);
                WriteJson(Path.Combine(dir, Sanitize(c.Code) + ".json"), _conformityReport[c.Code]);
                var text = new StringBuilder();
                text.AppendLine($"Conformidade da empresa {c.Code} ({c.Database}) — {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
                foreach (var e in entries)
                    text.AppendLine((e.Removed ? "[REMOVIDO] " : "[FALHOU]   ") + $"{e.ObjectType} {e.Name} — {e.Reason}" + (e.Error != null ? " | " + e.Error : string.Empty));
                File.WriteAllText(Path.Combine(dir, Sanitize(c.Code) + ".log"), text.ToString(), new UTF8Encoding(true));
            }
            catch (Exception) { /* o registo não deve esconder o resultado principal */ }
        }

        // ---- 2. dados da instalação ------------------------------------------------------------
        // Só alguns dados do Priempre, em JSON (não vai o backup do Priempre). Quem os usa é o processo da infraestrutura,
        // que os lê do repositório intermédio e os insere na subscrição destino por API.
        private void StepInstallation(CancellationToken ct, bool dry)
        {
            var items = _session.Data.InstallationItems.Where(i => i.IsSelected).ToList();
            if (items.Count == 0) { Info("Dados da instalação: nenhum item seleccionado — ignorado"); return; }
            _stepHadItems.Add(StepInstalacao);

            var dir = Path.Combine(_root, "instalacao");
            if (!dry) Directory.CreateDirectory(dir);
            var exported = new List<string>();
            int n = 0;

            // utilizadores que seguem para a migração (os acessos só se exportam para estes)
            var users = new HashSet<string>(
                _session.Data.Users.Where(u => u.IsSelected && u.HasCegidId).Select(u => u.Id), StringComparer.OrdinalIgnoreCase);

            foreach (var item in items)
            {
                ct.ThrowIfCancellationRequested();
                Info($"A exportar: {item.Label}…");

                if (item.Id == "i1")
                {
                    // perfis de utilizador e respectivas traduções
                    var perfis = Query(_priempreConn, "select Codigo, Nome from Perfis order by Codigo");
                    var idiomas = Query(_priempreConn, "select Perfil, Idioma, Codigo, Nome from PerfisIdiomas order by Perfil, Idioma")
                        .Rows.Cast<DataRow>().GroupBy(r => Convert.ToString(r["Perfil"]).Trim(), StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(g => g.Key, g => g.Select(r => new { idioma = Convert.ToInt32(r["Idioma"]), codigo = Convert.ToString(r["Codigo"]).Trim(), nome = Convert.ToString(r["Nome"]).Trim() }).ToList(), StringComparer.OrdinalIgnoreCase);
                    var data = perfis.Rows.Cast<DataRow>().Select(r =>
                    {
                        var code = Convert.ToString(r["Codigo"]).Trim();
                        return new { codigo = code, nome = Convert.ToString(r["Nome"]).Trim(), traducoes = idiomas.TryGetValue(code, out var l) ? l : null };
                    }).ToList();
                    ExportArtifact(dir, "perfis", data, $"{data.Count} perfis", dry, exported);
                }
                else if (item.Id == "i2")
                {
                    // acessos dos perfis: operações permitidas por aplicação e permissões por entidade/atributo
                    var operacoes = Query(_priempreConn, "select Perfil, Aplicacao, Operacao from OperacoesPerfis order by Perfil, Aplicacao, Operacao")
                        .Rows.Cast<DataRow>().GroupBy(r => new { P = Convert.ToString(r["Perfil"]).Trim(), A = Convert.ToString(r["Aplicacao"]).Trim() })
                        .Select(g => new { perfil = g.Key.P, aplicacao = g.Key.A, operacoes = g.Select(r => Convert.ToString(r["Operacao"]).Trim()).ToList() }).ToList();
                    var variaveis = Rows(Query(_priempreConn, "select Perfil, Empresa, Aplicacao, Entidade, Atributo, Operacao from PermissoesVarPerfis order by Perfil, Empresa, Aplicacao"));
                    ExportArtifact(dir, "acessos-perfis", new { operacoesPorAplicacao = operacoes, permissoesPorAtributo = variaveis },
                        $"{operacoes.Count} conjuntos de operações e {variaveis.Count} permissões por atributo", dry, exported);
                }
                else if (item.Id == "i3")
                {
                    // acessos dos utilizadores às aplicações e submódulos (só dos utilizadores que migram)
                    var apps = Query(_priempreConn, "select Utilizador, Apl from UtilizadoresAplicacoes order by Utilizador, Apl")
                        .Rows.Cast<DataRow>().Where(r => users.Contains(Convert.ToString(r["Utilizador"]).Trim()))
                        .GroupBy(r => Convert.ToString(r["Utilizador"]).Trim(), StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(g => g.Key, g => g.Select(r => Convert.ToString(r["Apl"]).Trim()).ToList(), StringComparer.OrdinalIgnoreCase);
                    var subs = Query(_priempreConn, "select Utilizador, Submodulo from UtilizadoresSubmodulos order by Utilizador, Submodulo")
                        .Rows.Cast<DataRow>().Where(r => users.Contains(Convert.ToString(r["Utilizador"]).Trim()))
                        .GroupBy(r => Convert.ToString(r["Utilizador"]).Trim(), StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(g => g.Key, g => g.Select(r => Convert.ToString(r["Submodulo"]).Trim()).ToList(), StringComparer.OrdinalIgnoreCase);
                    var data = users.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).Select(code => new
                    {
                        utilizador = code,
                        aplicacoes = apps.TryGetValue(code, out var a) ? a : new List<string>(),
                        submodulos = subs.TryGetValue(code, out var s) ? s : new List<string>(),
                    }).ToList();
                    ExportArtifact(dir, "acessos-utilizadores", data, $"acessos de {data.Count} utilizadores", dry, exported);
                }
                else
                {
                    // aplicações activas por empresa e informação da instalação
                    var apps = Query(_priempreConn, "select Codigo, Apl from EmpresasAplicacoes order by Codigo, Apl")
                        .Rows.Cast<DataRow>().GroupBy(r => Convert.ToString(r["Codigo"]).Trim(), StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(g => g.Key, g => g.Select(r => Convert.ToString(r["Apl"]).Trim()).ToList(), StringComparer.OrdinalIgnoreCase);
                    var data = new
                    {
                        origem = $"{_session.Erp.LineName} / {_session.Erp.InstanceName}",
                        versao = _session.DetectedVersion,
                        empresas = _session.Data.Companies.Where(c => c.IsSelected).Select(c => new
                        {
                            codigo = c.Code, nome = c.Name, estado = c.Status,
                            aplicacoes = apps.TryGetValue(c.Code, out var a) ? a : new List<string>(),
                        }).ToList(),
                    };
                    ExportArtifact(dir, "instalacao", data, $"informação de {data.empresas.Count} empresas", dry, exported);
                }
                SetStepPercent(StepInstalacao, ++n * 100 / items.Count, "A decorrer…");
            }
            _manifestArtifacts[StepInstalacao] = exported;
        }

        /// <summary>Grava um artefacto estruturado em JSON, no envelope comum (tipo, versão do esquema, data), ou só regista (dry-run).</summary>
        private void ExportArtifact(string dir, string type, object data, string summary, bool dry, List<string> exported)
        {
            if (dry) { Info($"[dry-run] seria exportado {type}.json ({summary})"); return; }
            var file = Path.Combine(dir, type + ".json");
            WriteArtifact(file, type, data);
            _bytes += new FileInfo(file).Length;
            Ok($"{type}.json exportado — {summary} ({SizeFormat.Format(new FileInfo(file).Length)})");
            exported.Add("instalacao/" + type + ".json");
        }

        /// <summary>Envelope comum a todos os JSON de dados: tipo, versão do esquema (proposta, a confirmar com a infraestrutura) e data.</summary>
        private void WriteArtifact(string path, string type, object data)
        {
            WriteJson(path, new Dictionary<string, object>
            {
                ["tipo"] = type,
                ["versaoEsquema"] = 1,
                ["geradoEm"] = DateTime.Now.ToString("o"),
                ["dados"] = data,
            });
        }
        // ---- 3. utilizadores -------------------------------------------------------------------
        private void StepUsers(bool dry)
        {
            var selected = _session.Data.Users.Where(u => u.IsSelected).ToList();
            if (selected.Count == 0) { Info("Utilizadores: nenhum utilizador seleccionado — ignorado"); return; }
            _stepHadItems.Add(StepUtilizadores);

            var withCegid = new HashSet<string>(selected.Where(u => u.HasCegidId).Select(u => u.Id), StringComparer.OrdinalIgnoreCase);
            int ignored = selected.Count - withCegid.Count;
            Info($"A mapear {selected.Count} utilizadores para Cegid ID…");
            if (ignored > 0) Warn($"{ignored} utilizadores sem Cegid ID — ignorados");

            // nunca se exporta a password
            var table = Query(_priempreConn,
                "select Codigo, Nome, Email, Activo, Administrador, SuperAdministrador, PerfilSugerido, CegidAccountUserID from Utilizadores order by Codigo");
            var rows = table.Rows.Cast<DataRow>().Where(r => withCegid.Contains(Convert.ToString(r["Codigo"]))).ToList();

            if (!dry)
            {
                var dir = Path.Combine(_root, "utilizadores");
                Directory.CreateDirectory(dir);
                WriteArtifact(Path.Combine(dir, "utilizadores.json"), "utilizadores", rows.Select(r => RowToDictionary(r)).ToList());
                Ok($"{rows.Count} utilizadores exportados (sem passwords)");
            }
            else Info($"[dry-run] seriam exportados {rows.Count} utilizadores");
            _manifestArtifacts[StepUtilizadores] = new { exportados = rows.Count, ignoradosSemCegidId = ignored };
        }

        // ---- 4. reportes ---------------------------------------------------------------------
        private void StepReports(bool dry)
        {
            var reports = _session.Data.Reports.Where(r => r.IsSelected && r.IsEnabled).ToList();
            if (reports.Count == 0) { Info("Reportes customizados: nenhum reporte seleccionado — ignorado"); return; }
            _stepHadItems.Add(StepReportes);

            Info($"A copiar {reports.Count} reportes customizados…");
            var copied = new List<object>();
            int n = 0;
            foreach (var r in reports)
            {
                var name = Path.HasExtension(r.FileName) ? r.FileName : r.FileName + ".rpt";
                var source = _reportsFolder == null ? null : Path.Combine(_reportsFolder, name);
                if (source == null || !File.Exists(source))
                {
                    _warnings++;
                    Warn($"Reporte {name}: ficheiro não encontrado em {_reportsFolder ?? "(pasta de reportes desconhecida)"}");
                }
                else if (!dry)
                {
                    var dir = Path.Combine(_root, "reportes", Sanitize(string.IsNullOrEmpty(r.EmpresaId) ? "_globais" : r.EmpresaId));
                    Directory.CreateDirectory(dir);
                    var dest = Path.Combine(dir, name);
                    File.Copy(source, dest, true);
                    _bytes += new FileInfo(dest).Length;
                    copied.Add(new { reporte = name, empresa = r.EmpresaId, ficheiro = $"reportes/{Sanitize(string.IsNullOrEmpty(r.EmpresaId) ? "_globais" : r.EmpresaId)}/{name}" });
                }
                else copied.Add(new { reporte = name, empresa = r.EmpresaId });
                SetStepPercent(StepReportes, ++n * 100 / reports.Count, "A decorrer…");
            }
            if (!dry) Ok($"{copied.Count} de {reports.Count} reportes copiados");
            else Info($"[dry-run] seriam copiados {copied.Count} reportes");
            _manifestArtifacts[StepReportes] = copied;
        }

        // ---- 5. anexos -----------------------------------------------------------------------
        private void StepAttachments(CancellationToken ct, bool dry)
        {
            var rows = _session.Data.Attachments.Where(a => a.EffectiveSelectedCount > 0).ToList();
            var files = rows.SelectMany(a => a.EligibleFiles.Where(f => f.IsSelected).Select(f => (Row: a, File: f))).ToList();
            if (files.Count == 0) { Info("Anexos: nenhum anexo seleccionado — ignorado"); return; }
            _stepHadItems.Add(StepAnexos);

            long totalBytes = files.Sum(x => x.File.SizeBytes);
            Info($"A copiar {files.Count} anexos ({SizeFormat.Format(totalBytes)}) de {rows.Count} tabelas…");
            var csv = new StringBuilder("empresa;tabela;id;ficheiro_original;descricao;registo;data;utilizador;ficheiro_copiado;tamanho_bytes;sha256\r\n");
            int done = 0, missing = 0;
            string lastGroup = null;

            foreach (var (row, file) in files)
            {
                ct.ThrowIfCancellationRequested();
                var group = row.EmpresaCode + " / " + row.FolderName;
                if (group != lastGroup) { Info($"Anexos {group}…"); lastGroup = group; }

                if (!file.HasFile || string.IsNullOrEmpty(file.DiskPath) || !File.Exists(file.DiskPath))
                {
                    missing++; _warnings++;
                    Warn($"Anexo {file.FileName} ({file.Id}): ficheiro não encontrado — ignorado");
                }
                else
                {
                    var relative = Path.Combine("anexos", Sanitize(row.EmpresaCode), Sanitize(row.FolderName), Path.GetFileName(file.DiskPath));
                    string hash = string.Empty;
                    if (!dry)
                    {
                        var dest = Path.Combine(_root, relative);
                        Directory.CreateDirectory(Path.GetDirectoryName(dest));
                        File.Copy(file.DiskPath, dest, true);
                        _bytes += file.SizeBytes;
                        if (_session.VerifyIntegrity)
                        {
                            hash = Sha256(file.DiskPath);
                            if (!string.Equals(hash, Sha256(dest), StringComparison.OrdinalIgnoreCase))
                                throw new InvalidOperationException($"Checksum diferente após copiar {file.FileName}");
                        }
                    }
                    csv.AppendLine(string.Join(";", Csv(row.EmpresaCode), Csv(row.FolderName), Csv(file.Id), Csv(file.FileName), Csv(file.Description),
                        Csv(file.RecordKey), file.Date.ToString("yyyy-MM-dd"), Csv(file.User), Csv(relative.Replace('\\', '/')), file.SizeBytes, hash));
                }

                done++;
                if (done % 10 == 0 || done == files.Count)
                    SetStepPercent(StepAnexos, done * 100 / files.Count, "A decorrer…");
            }

            if (!dry)
            {
                Directory.CreateDirectory(Path.Combine(_root, "anexos"));
                File.WriteAllText(Path.Combine(_root, "anexos", "anexos.csv"), csv.ToString(), new UTF8Encoding(true));
                Ok($"{done - missing} anexos copiados ({SizeFormat.Format(totalBytes)})" + (_session.VerifyIntegrity ? " — checksums SHA-256 verificados" : string.Empty));
            }
            else Info($"[dry-run] seriam copiados {done - missing} anexos");
            _manifestArtifacts[StepAnexos] = new { copiados = done - missing, emFalta = missing, bytes = totalBytes, indice = "anexos/anexos.csv" };
        }

        // ---- manifest -------------------------------------------------------------------------
        private void WriteManifest(bool dry)
        {
            var sub = _session.SelectedSubscription;
            var manifest = new Dictionary<string, object>
            {
                ["ferramenta"] = "Cegid Neo Migration Tool",
                ["criadoEm"] = DateTime.Now.ToString("o"),
                ["simulacao"] = true, // pasta de testes: mais tarde será um upload para a cloud
                ["origem"] = new { linha = _session.Erp.LineName, instancia = _session.Erp.InstanceName, versao = _session.DetectedVersion, utilizador = _session.LocalUsername },
                ["destino"] = sub == null ? null : new { nome = sub.Name, subscricao = sub.Id },
                ["notificacao"] = new
                {
                    email = _session.NotificationEmail,
                    nota = "Quando a infraestrutura Cegid Neo concluir a passagem do repositório para a subscrição (pode demorar horas), é enviado um email para este endereço."
                },
                ["opcoes"] = new { verificarIntegridade = _session.VerifyIntegrity, backupAutomatico = _session.AutoBackup, ignorarErrosNaoCriticos = _session.IgnoreNonCriticalErrors },
                ["artefactos"] = _manifestArtifacts,
                ["totais"] = new { bytes = _bytes, erros = _errors, avisos = _warnings },
            };
            WriteJson(Path.Combine(_root, "manifest.json"), manifest);
            Ok("manifest.json criado");
        }

        // ---- SQL ------------------------------------------------------------------------------
        private static void BackupDatabase(string connectionString, string database, string file, CancellationToken ct)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            using (var cn = new SqlConnection(connectionString))
            {
                cn.Open();
                using (var cmd = cn.CreateCommand())
                {
                    cmd.CommandTimeout = 0; // sem limite: bases grandes demoram
                    cmd.CommandText = $"BACKUP DATABASE [{database.Replace("]", "]]")}] TO DISK = @file WITH COPY_ONLY, INIT, COMPRESSION, CHECKSUM";
                    cmd.Parameters.AddWithValue("@file", file);
                    using (ct.Register(() => { try { cmd.Cancel(); } catch (Exception) { } }))
                    {
                        try { cmd.ExecuteNonQuery(); }
                        catch (SqlException) when (ct.IsCancellationRequested) { throw new OperationCanceledException(ct); }
                    }
                }
            }
        }

        private static void VerifyBackup(string connectionString, string file, CancellationToken ct)
        {
            using (var cn = new SqlConnection(connectionString))
            {
                cn.Open();
                using (var cmd = cn.CreateCommand())
                {
                    cmd.CommandTimeout = 0;
                    cmd.CommandText = "RESTORE VERIFYONLY FROM DISK = @file WITH CHECKSUM";
                    cmd.Parameters.AddWithValue("@file", file);
                    using (ct.Register(() => { try { cmd.Cancel(); } catch (Exception) { } }))
                        cmd.ExecuteNonQuery();
                }
            }
        }

        private static DataTable Query(string connectionString, string sql)
        {
            using (var adapter = new SqlDataAdapter(sql, connectionString))
            {
                var table = new DataTable();
                adapter.Fill(table);
                return table;
            }
        }

        // ---- utilitários ------------------------------------------------------------------------
        private void WriteJson(string path, object value)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, _json.Serialize(value), new UTF8Encoding(true));
        }

        private static List<Dictionary<string, object>> Rows(DataTable t) => t.Rows.Cast<DataRow>().Select(RowToDictionary).ToList();

        private static Dictionary<string, object> RowToDictionary(DataRow r)
        {
            var d = new Dictionary<string, object>();
            foreach (DataColumn c in r.Table.Columns) d[c.ColumnName] = r[c] is DBNull ? null : r[c];
            return d;
        }

        private static string Sha256(string path)
        {
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty);
        }

        private static string Csv(string value) => "\"" + (value ?? string.Empty).Replace("\"", "\"\"").Replace("\r", " ").Replace("\n", " ") + "\"";

        private static string Sanitize(string name)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) name = (name ?? string.Empty).Replace(c, '_');
            return string.IsNullOrWhiteSpace(name) ? "_" : name.Trim();
        }

        private static string Elapsed(System.Diagnostics.Stopwatch sw) =>
            sw.Elapsed.TotalSeconds < 90 ? $"{sw.Elapsed.TotalSeconds:0}s" : $"{sw.Elapsed.TotalMinutes:0.0} min";

        private void Info(string m) => Log?.Invoke("[INFO] " + m);
        private void Ok(string m) => Log?.Invoke("[OK] " + m);
        private void Warn(string m) => Log?.Invoke("[WARN] " + m);
        private void Error(string m) => Log?.Invoke("[ERRO] " + m);
    }
}
