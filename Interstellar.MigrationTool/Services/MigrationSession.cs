using System;
using System.Linq;
using Interstellar.MigrationTool.Services.Conformity;
using Interstellar.MigrationTool.Models;

namespace Interstellar.MigrationTool.Services
{
    /// <summary>
    /// Cross-page session state for the wizard: local auth result, destination
    /// subscription choice and migration options. Equivalent to the scattered
    /// top-level JS variables (selSubId, selSubName, winauth checkbox, etc.).
    /// </summary>
    public class MigrationSession
    {
        public MigrationDataService Data { get; }
        public CompanyDependencyService CompanyDependency { get; }

        // Step 0 — Autenticação local
        public string Instance { get; set; } = "Default";
        public string DetectedVersion { get; set; } = PrimaveraEnvironment.GetVersionLabel();
        public PrimaveraLine Line { get; set; } = PrimaveraLine.Evolution;
        public PrimaveraV10Service Erp { get; } = new PrimaveraV10Service();
        public bool IsLocalAuthenticated { get; set; }
        public string LocalUsername { get; set; }
        public string LocalProfile { get; set; }
        public int CompanyCountDetected => Data?.Companies.Count ?? 0;

        // Step 1 — Subscrição destino
        public bool IsCegidAuthenticated { get; set; }
        public CegidAccountAuthService CegidAuth { get; } = new CegidAccountAuthService();
        public CegidToken CegidToken { get; set; }
        public SubscriptionItem SelectedSubscription { get; set; }

        // Step 3 — Opções de migração
        /// <summary>Email a notificar quando a infraestrutura Cegid Neo concluir a passagem para a subscrição.</summary>
        public string NotificationEmail { get; set; }
        /// <summary>Pasta de testes para onde segue a migração (mais tarde: upload para a cloud).</summary>
        public string TargetFolder { get; set; } = MigrationRunner.DefaultFolder;

        /// <summary>Análise de conformidade das BDs (objectos SQL de uso local) e escolhas do utilizador.</summary>
        public ConformityPlan Conformity { get; } = new ConformityPlan();
        public ConformityRules ConformityRules { get; set; } = ConformityRules.Load();
        /// <summary>Resolução do nome da BD de uma empresa e da respectiva ligação (substituíveis em testes).</summary>
        public Func<string, string> ResolveCompanyDatabase { get; set; }
        public Func<string, string> ResolveConnection { get; set; }
        public Func<string> ResolveDefinitionFolder { get; set; }

        public bool VerifyIntegrity { get; set; } = true;
        public bool AutoBackup { get; set; } = true;
        public bool DryRun { get; set; }
        public bool IgnoreNonCriticalErrors { get; set; }

        public MigrationSession()
        {
            ResolveCompanyDatabase = code => Erp.DatabaseOf(code);
            ResolveConnection = db => Erp.ConnectionStringOf(db);
            ResolveDefinitionFolder = () => Erp.DefinitionFolder;
            Data = new MigrationDataService();
            CompanyDependency = new CompanyDependencyService(
                Data.Companies,
                Data.Reports.Cast<ICompanyScopedItem>(),
                Data.Attachments.Cast<ICompanyScopedItem>());
            Data.ArtifactsReloaded += (s, e) => CompanyDependency.Attach();
        }
    }
}
