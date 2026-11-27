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

        public bool IsConnected => Plataforma != null && Plataforma.Inicializada;

        /// <summary>Autenticação standard (utilizador + password Primavera).</summary>
        public PrimaveraLoginResult Login(string instance, PrimaveraLine line, string user, string password)
        {
            Close();

            _instance = instance;
            Plataforma = new StdPlatBS();

            var confApl = new StdBSConfApl
            {
                AbvtApl = "ADM",
                NomeAplicacao = "Interstellar Migration Tool",
                Utilizador = user,
                PwdUtilizador = password,
                Instancia = instance,
                AutenticacaoWindows = false,
            };

            try
            {
                Plataforma.AbrePlataforma((EnumTipoPlataforma)(int)line, confApl);

                if (!Plataforma.Inicializada)
                    throw new InvalidOperationException("Plataforma não inicializada.");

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
            installation.Add(new InstallationItem { Id = "i1", Label = $"Priempre (dados empresa da instalação — {companies.Count} empresas)", IsSelected = true });
            installation.Add(new InstallationItem { Id = "i2", Label = $"Perfis de utilizador ({perfis} perfis definidos)", IsSelected = true });
            installation.Add(new InstallationItem { Id = "i3", Label = "Parâmetros gerais da instalação", IsSelected = true });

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
                        "select ext, count(*) n, max(Data) ult from (" +
                        " select case when charindex('.', reverse(FicheiroOrig)) > 0" +
                        "   then lower(right(FicheiroOrig, charindex('.', reverse(FicheiroOrig))))" +
                        "   else '(sem extensão)' end ext, Data from Anexos) t group by ext order by ext");
                }
                catch (Exception)
                {
                    continue; // empresa sem base de dados acessível / sem tabela de anexos
                }

                foreach (DataRow r in table.Rows)
                {
                    attachments.Add(new AttachmentFolderItem
                    {
                        Id = "a" + (++attachmentIndex),
                        FolderName = "Anexos " + Convert.ToString(r["ext"]),
                        FileCount = Convert.ToInt32(r["n"]),
                        SizeGB = 0, // o tamanho em disco não está registado na base de dados
                        LastModified = r["ult"] is DateTime d ? d : DateTime.MinValue,
                        EmpresaId = company.Id,
                        EmpresaCode = company.Code,
                    });
                }
            }

            data.ReplaceAll(companies, installation, users, reports, attachments);
        }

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
