using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using Interstellar.MigrationTool.Models;

namespace Interstellar.MigrationTool.Services
{
    /// <summary>
    /// Mantém os artefactos da sessão do wizard. As listas de origem (empresas,
    /// instalação, utilizadores, reportes e anexos) são carregadas da instalação
    /// Primavera v10 por <see cref="PrimaveraV10Service"/>; as subscrições Interstellar
    /// continuam a ser dados de demonstração até existir integração com o Cegid Account.
    /// </summary>
    public class MigrationDataService
    {
        public BindingList<CompanyItem> Companies { get; } = new BindingList<CompanyItem>();
        public BindingList<InstallationItem> InstallationItems { get; } = new BindingList<InstallationItem>();
        public BindingList<UserItem> Users { get; } = new BindingList<UserItem>();
        public BindingList<ReportItem> Reports { get; } = new BindingList<ReportItem>();
        public BindingList<AttachmentFolderItem> Attachments { get; } = new BindingList<AttachmentFolderItem>();
        public BindingList<SubscriptionItem> Subscriptions { get; } = new BindingList<SubscriptionItem>();

        /// <summary>Disparado depois de os artefactos serem (re)carregados da instalação.</summary>
        public event EventHandler ArtifactsReloaded;

        /// <summary>Códigos das empresas carregadas (para os filtros "Empresa" dos cartões).</summary>
        public IEnumerable<string> CompanyCodes => Companies.Select(c => c.Code);

        // As subscrições são carregadas do Cegid Account depois da autenticação (ver SubscricaoPage).

        public void ReplaceAll(
            IEnumerable<CompanyItem> companies,
            IEnumerable<InstallationItem> installation,
            IEnumerable<UserItem> users,
            IEnumerable<ReportItem> reports,
            IEnumerable<AttachmentFolderItem> attachments)
        {
            Fill(Companies, companies);
            Fill(InstallationItems, installation);
            Fill(Users, users);
            Fill(Reports, reports);
            Fill(Attachments, attachments);
            ArtifactsReloaded?.Invoke(this, EventArgs.Empty);
        }

        private static void Fill<T>(BindingList<T> target, IEnumerable<T> items)
        {
            target.RaiseListChangedEvents = false;
            target.Clear();
            foreach (var item in items) target.Add(item);
            target.RaiseListChangedEvents = true;
            target.ResetBindings();
        }
    }
}
