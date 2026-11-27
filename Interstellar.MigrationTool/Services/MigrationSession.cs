using System.Linq;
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
        public SubscriptionItem SelectedSubscription { get; set; }

        // Step 3 — Opções de migração
        public bool VerifyIntegrity { get; set; } = true;
        public bool AutoBackup { get; set; } = true;
        public bool DryRun { get; set; }
        public bool IgnoreNonCriticalErrors { get; set; }

        public MigrationSession()
        {
            Data = new MigrationDataService();
            CompanyDependency = new CompanyDependencyService(
                Data.Companies,
                Data.Reports.Cast<ICompanyScopedItem>(),
                Data.Attachments.Cast<ICompanyScopedItem>());
            Data.ArtifactsReloaded += (s, e) => CompanyDependency.Attach();
        }
    }
}
