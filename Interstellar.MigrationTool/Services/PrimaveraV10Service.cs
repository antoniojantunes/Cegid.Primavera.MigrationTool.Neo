using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using AdmBE100;
using AdmEngine100;
using Interstellar.MigrationTool.Models;
using StdPlatBS100;
using static StdBE100.StdBETipos;

namespace Interstellar.MigrationTool.Services
{
    /// <summary>Linhas de produto Primavera v10 (valores de EnumTipoPlataforma).</summary>
    public enum PrimaveraLine
    {
        Executive = 0,
        Professional = 1,
        Evolution = 3
    }

    /// <summary>Resultado de uma autenticação standard bem sucedida.</summary>
    public class PrimaveraLoginResult
    {
        public string UserCode { get; set; }
        public string UserName { get; set; }
        public bool IsSystemAdministrator { get; set; }
    }

    /// <summary>
    /// Acesso à instalação local Primavera v10 através da API da plataforma
    /// (StdPlatBS / AdmBS): autenticação standard e leitura dos artefactos migráveis.
    /// </summary>
    public class PrimaveraV10Service : IDisposable
    {
        private StdPlatBS Plataforma;
        private string _instance;
        private PrimaveraLine _line;

        /// <summary>Pasta onde estão os ficheiros dos anexos (obtida pela API; fallback: configuração da instalação).</summary>
        public string AttachmentsFolder { get; private set; }

        /// <summary>Anexos registados na base de dados mas sem ficheiro na pasta de anexos (ignorados).</summary>
        public int AttachmentsWithoutFile { get; private set; }

        public bool IsConnected => Plataforma != null && Plataforma.Inicializada;

        /// <summary>
        /// Autenticação local: standard (utilizador + password Primavera) ou Windows. Na autenticação Windows
        /// procura-se o utilizador Primavera associado ao utilizador Windows actual (como no GotoPeople/EngineV10).
        /// </summary>
        public PrimaveraLoginResult Login(string instance, PrimaveraLine line, string user, string password, bool windowsAuth = false)
        {
            Close();

            _instance = instance;
            _line = line;
            Plataforma = new StdPlatBS();

            var confApl = new StdBSConfApl
            {
                AbvtApl = "ERP",
                NomeAplicacao = "ERP",
                Utilizador = user,
                PwdUtilizador = password,
                Instancia = instance,
                AutenticacaoWindows = windowsAuth,
            };

            try
            {
                Plataforma.AbrePlataforma((EnumTipoPlataforma)(int)line, confApl);

                if (!Plataforma.Inicializada)
                    throw new InvalidOperationException("Plataforma não inicializada.");

                if (windowsAuth)
                {
                    // utilizador Primavera associado ao utilizador Windows (Environment.UserName), como no RosePeople/GotoPeople
                    var associado = Plataforma.Administrador.NovoMotorAdm.Utilizadores.DaLoginPrimavera(Environment.UserName);
                    if (associado == null || string.IsNullOrWhiteSpace(associado.Utilizador))
                        throw new InvalidOperationException(
                            $"Não existe utilizador PRIMAVERA associado ao utilizador Windows {Environment.UserName}.");

                    user = associado.Utilizador;
                    password = associado.Password;
                    password = Plataforma.Criptografia.AESDecrypt(password);
                }

                var utilizadores = Plataforma.Administrador.MotorAdm.Utilizadores;
                switch (utilizadores.Login(user, password))
                {
                    case clsUtilizadores.EnumLogin.lgOK:
                        break;
                    case clsUtilizadores.EnumLogin.lgDesactivado:
                        throw new InvalidOperationException("Utilizador desactivado.");
                    case clsUtilizadores.EnumLogin.lgPassIncorrecta:
                        throw new InvalidOperationException("Password inválida.");
                    default:
                        throw new InvalidOperationException("Utilizador inexistente.");
                }

                var ficha = utilizadores.Edita(user);
                return new PrimaveraLoginResult
                {
                    UserCode = ficha.Codigo,
                    UserName = ficha.Nome,
                    IsSystemAdministrator = ficha.Administrador || ficha.SuperAdministrador,
                };
            }
            catch
            {
                Close();
                throw;
            }
        }

        /// <summary>Lê da instalação autenticada todos os artefactos e preenche <paramref name="data"/>.</summary>
        public void LoadArtifacts(MigrationDataService data, Action<string> progress = null)
        {
            if (!IsConnected) throw new InvalidOperationException("Sem sessão Primavera activa.");
            void Report(string text) => progress?.Invoke(text);

            var companies = new List<CompanyItem>();
            var users = new List<UserItem>();
            var installation = new List<InstallationItem>();
            var reports = new List<ReportItem>();
            var attachments = new List<AttachmentFolderItem>();

            Report("A ler empresas…");
            foreach (AdmBEEmpresa e in Plataforma.Administrador.NovoMotorAdm.Empresas.ListaEmpresas(false))
            {
                companies.Add(new CompanyItem
                {
                    Id = e.Identificador,
                    Code = e.Identificador,
                    Name = e.IDNome,
                    Status = e.Inactiva ? "Inactiva" : "Activa",
                    IsSelected = true,
                });
            }

            var priempre = Plataforma.BaseDados.DaNomeBDdoPRIEMPRE();

            Report("A ler utilizadores…");
            foreach (DataRow r in Query(priempre, "select Codigo, Nome, CegidAccountUserID, Activo from Utilizadores order by Codigo").Rows)
            {
                var cegidId = Convert.ToString(r["CegidAccountUserID"]);
                bool active = !(r["Activo"] is bool b) || b;
                users.Add(new UserItem
                {
                    Id = Convert.ToString(r["Codigo"]),
                    Username = Convert.ToString(r["Codigo"]),
                    FullName = Convert.ToString(r["Nome"]),
                    HasCegidId = !string.IsNullOrWhiteSpace(cegidId),
                    IsSelected = active && !string.IsNullOrWhiteSpace(cegidId),
                });
            }

            Report("A ler perfis e parâmetros da instalação…");
            int perfis = Convert.ToInt32(Query(priempre, "select count(*) from Perfis").Rows[0][0]);
            // só alguns dados do Priempre, exportados em JSON (o backup do Priempre não segue)
            installation.Add(new InstallationItem { Id = "i1", Label = $"Perfis de utilizador ({perfis} perfis definidos)", IsSelected = true });
            installation.Add(new InstallationItem { Id = "i2", Label = "Acessos e permissões dos perfis", IsSelected = true });
            installation.Add(new InstallationItem { Id = "i3", Label = "Acessos dos utilizadores às aplicações e submódulos", IsSelected = true });
            installation.Add(new InstallationItem { Id = "i4", Label = $"Aplicações por empresa e informação da instalação ({companies.Count} empresas)", IsSelected = true });

            Report("A ler reportes customizados…");
            int reportIndex = 0;
            foreach (DataRow r in Query(priempre,
                "select Apl, Mapa, Categoria, Descricao, Empresa from Mapas where Custom = 1 order by Empresa, Apl, Mapa").Rows)
            {
                var empresa = Convert.ToString(r["Empresa"])?.Trim() ?? string.Empty;
                reports.Add(new ReportItem
                {
                    Id = "r" + (++reportIndex),
                    FileName = Convert.ToString(r["Mapa"]),
                    Option = FirstNonEmpty(Convert.ToString(r["Categoria"]), Convert.ToString(r["Descricao"]), Convert.ToString(r["Apl"])),
                    EmpresaId = empresa,
                    EmpresaCode = string.IsNullOrEmpty(empresa) ? "(Todas)" : empresa,
                });
            }

            AttachmentsFolder = ResolveAttachmentsFolder();
            var sizesOnDisk = ReadAttachmentSizes(AttachmentsFolder);
            bool folderFound = !string.IsNullOrEmpty(AttachmentsFolder);
            AttachmentsWithoutFile = 0;

            int attachmentIndex = 0;
            int done = 0;
            foreach (var company in companies)
            {
                done++;
                Report($"A ler anexos ({done}/{companies.Count}) — {company.Code}…");
                DataTable table;
                try
                {
                    table = Query(Plataforma.BaseDados.DaNomeBDdaEmpresa(company.Code),
                        "select Id, Tabela, Chave, FicheiroOrig, Descricao, Data, Utilizador from Anexos " +
                        // documentos oficiais não são apresentados nem migrados
                        "where isnull(DocumentoOficial, 0) = 0 order by Tabela, Data desc");
                }
                catch (Exception)
                {
                    continue; // empresa sem base de dados acessível / sem tabela de anexos
                }

                // uma linha por tabela, com o detalhe de cada anexo
                var byTable = new System.Collections.Generic.SortedDictionary<int, AttachmentFolderItem>();
                foreach (DataRow r in table.Rows)
                {
                    var attachmentId = Convert.ToString(r["Id"]);
                    bool onDisk = sizesOnDisk.TryGetValue(attachmentId.Trim('{', '}').ToLowerInvariant(), out var disk);
                    long size = onDisk ? disk.Size : 0;

                    // sem ficheiro na pasta de anexos não há nada para migrar (ex.: bases de dados restauradas sem os ficheiros)
                    if (folderFound && !onDisk)
                    {
                        AttachmentsWithoutFile++;
                        continue;
                    }

                    int tabela = r["Tabela"] is DBNull ? -1 : Convert.ToInt32(r["Tabela"]);
                    if (!byTable.TryGetValue(tabela, out var folder))
                    {
                        folder = new AttachmentFolderItem
                        {
                            Id = "a" + (++attachmentIndex),
                            FolderName = AttachmentTables.NameOf(tabela),
                            EmpresaId = company.Id,
                            EmpresaCode = company.Code,
                        };
                        byTable.Add(tabela, folder);
                    }

                    folder.Files.Add(new AttachmentFileItem
                    {
                        Id = attachmentId,
                        HasFile = onDisk,
                        SizeBytes = size,
                        DiskPath = onDisk ? disk.Path : null,
                        FileName = Convert.ToString(r["FicheiroOrig"])?.Trim(),
                        Description = Convert.ToString(r["Descricao"])?.Trim(),
                        RecordKey = Convert.ToString(r["Chave"])?.Trim(),
                        Date = r["Data"] is DateTime d ? d : DateTime.MinValue,
                        User = Convert.ToString(r["Utilizador"])?.Trim(),
                    });
                }
                attachments.AddRange(byTable.Values);
            }
            data.ReplaceAll(companies, installation, users, reports, attachments);
        }

        /// <summary>
        /// Pasta dos ficheiros de anexos: primeiro pela API da plataforma (RegistryPrimavera.DaPercursoAnexosEx;
        /// depois StdBSAnexos.DaPercursoAnexo — o seu directório); se não for possível, pela pasta de dados da instalação (runtime.config) + "ANEXOS".
        /// </summary>
        private string ResolveAttachmentsFolder()
        {
            try
            {
                var viaRegistry = Plataforma.RegistryPrimavera.DaPercursoAnexosEx("ADM", _instance);
                if (!string.IsNullOrWhiteSpace(viaRegistry) && System.IO.Directory.Exists(viaRegistry)) return viaRegistry;
            }
            catch (Exception)
            {
                // continua para a chamada seguinte
            }

            try
            {
                var anexos = Plataforma.Anexos;
                var method = anexos?.GetType().GetMethod("DaPercursoAnexo");
                if (method != null)
                {
                    var beType = method.GetParameters()[1].ParameterType;
                    var probe = "{" + Guid.NewGuid() + "}";
                    var path = method.Invoke(anexos, new[] { probe, Activator.CreateInstance(beType), probe + ".tmp" }) as string;
                    var dir = string.IsNullOrWhiteSpace(path) ? null : System.IO.Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir) && System.IO.Directory.Exists(dir)) return dir;
                }
            }
            catch (Exception)
            {
                // continua para o fallback
            }

            var dataPath = PrimaveraEnvironment.GetDataPath(_line.ToString(), _instance);
            if (!string.IsNullOrWhiteSpace(dataPath))
            {
                var dir = System.IO.Path.Combine(dataPath, "ANEXOS");
                if (System.IO.Directory.Exists(dir)) return dir;
            }
            return null;
        }

        /// <summary>Tamanho de cada ficheiro da pasta de anexos, por Id ({guid}.extensão → guid em minúsculas).</summary>
        private static System.Collections.Generic.Dictionary<string, (long Size, string Path)> ReadAttachmentSizes(string folder)
        {
            var sizes = new System.Collections.Generic.Dictionary<string, (long Size, string Path)>();
            if (string.IsNullOrEmpty(folder) || !System.IO.Directory.Exists(folder)) return sizes;

            foreach (var file in new System.IO.DirectoryInfo(folder).EnumerateFiles())
                sizes[System.IO.Path.GetFileNameWithoutExtension(file.Name).Trim('{', '}').ToLowerInvariant()] = (file.Length, file.FullName);
            return sizes;
        }

        // ---- acesso usado pela migração (preparado na thread da interface) ------------------------

        /// <summary>Nome da base de dados Priempre (instalação).</summary>
        public string PriempreDatabase => Plataforma.BaseDados.DaNomeBDdoPRIEMPRE();

        /// <summary>Nome da base de dados de uma empresa.</summary>
        public string DatabaseOf(string companyCode) => Plataforma.BaseDados.DaNomeBDdaEmpresa(companyCode);

        /// <summary>Connection string (.NET) de uma base de dados da instância autenticada.</summary>
        public string ConnectionStringOf(string database) => Plataforma.BaseDados.DaConnectionStringNET(database, _instance);

        /// <summary>
        /// Pasta dos reportes customizados: obtida pela API (RegistryPrimavera.DaPercursoMapasNovosEx);
        /// se falhar, deriva-a da pasta de dados da instalação (MAPAS\&lt;linha&gt;\NOVOS).
        /// </summary>
        public string CustomReportsFolder
        {
            get
            {
                try
                {
                    var viaApi = Plataforma.RegistryPrimavera.DaPercursoMapasNovosEx(_instance);
                    if (!string.IsNullOrWhiteSpace(viaApi) && System.IO.Directory.Exists(viaApi)) return viaApi;
                }
                catch (Exception)
                {
                    // continua para o fallback
                }

                var dataPath = PrimaveraEnvironment.GetDataPath(_line.ToString(), _instance);
                if (string.IsNullOrWhiteSpace(dataPath)) return null;
                var trimmed = dataPath.TrimEnd('\\');
                var line = System.IO.Path.GetFileName(trimmed);
                var root = System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(trimmed));
                var dir = System.IO.Path.Combine(root ?? string.Empty, "MAPAS", line, "NOVOS");
                return System.IO.Directory.Exists(dir) ? dir : null;
            }
        }
        /// <summary>
        /// Pasta de definição (DadosDef: ESTCOMUM.SQL, ESTFKS.SQL…): pela API (RegistryPrimavera.DaPercursoDadosDefEx);
        /// se falhar, deriva-a da pasta de dados da instalação.
        /// </summary>
        public string DefinitionFolder
        {
            get
            {
                try
                {
                    var viaApi = Plataforma.RegistryPrimavera.DaPercursoDadosDefEx(_instance);
                    if (!string.IsNullOrWhiteSpace(viaApi) && System.IO.Directory.Exists(viaApi)) return viaApi;
                }
                catch (Exception)
                {
                    // continua para o fallback
                }

                var dataPath = PrimaveraEnvironment.GetDataPath(_line.ToString(), _instance);
                if (string.IsNullOrWhiteSpace(dataPath)) return null;
                var root = System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(dataPath.TrimEnd('\\')));
                var dir = System.IO.Path.Combine(root ?? string.Empty, "DadosDef");
                return System.IO.Directory.Exists(dir) ? dir : null;
            }
        }

        public string InstanceName => _instance;
        public string LineName => _line.ToString();

        private DataTable Query(string database, string sql)
        {
            var connectionString = Plataforma.BaseDados.DaConnectionStringNET(database, _instance);
            using (var adapter = new SqlDataAdapter(sql, connectionString))
            {
                var table = new DataTable();
                adapter.Fill(table);
                return table;
            }
        }

        private static string FirstNonEmpty(params string[] values)
            => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim() ?? string.Empty;

        public void Close()
        {
            try { Plataforma?.FechaPlataforma(); }
            catch (Exception) { /* ignora erros ao fechar */ }
            Plataforma = null;
        }

        public void Dispose() => Close();
    }
}
