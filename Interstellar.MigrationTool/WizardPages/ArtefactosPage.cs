using System.Drawing;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Repository;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraGrid.Columns;
using DevExpress.XtraGrid.Views.Grid;
using DevExpress.XtraWizard;
using Interstellar.MigrationTool.Controls;
using Interstellar.MigrationTool.Models;
using Interstellar.MigrationTool.Services;

namespace Interstellar.MigrationTool.WizardPages
{
    /// <summary>
    /// Step 3 — "Artefactos a migrar". Hosts the five collapsible artifact
    /// cards (Empresas, Dados da instalação, Utilizadores, Reportes
    /// customizados, Anexos) inside a scrollable panel, plus the migration
    /// options checkboxes at the bottom.
    /// </summary>
    public class ArtefactosPage : WizardPage
    {
        private readonly MigrationSession _session;
        private readonly XtraScrollableControl _scroll;
        private ReportsCard _reportsCard;
        private AttachmentsCard _attachmentsCard;

        public ArtefactosPage(MigrationSession session)
        {
            _session = session;
            Name = "wizardPageArtefactos";
            Text = "Artefactos a migrar";
            DescriptionText = "Seleccione os artefactos e expanda cada um para escolher os itens específicos a incluir";

            _scroll = new XtraScrollableControl { Dock = DockStyle.Fill, AutoScroll = true };
            Controls.Add(_scroll);

            var warning = new LabelControl
            {
                Dock = DockStyle.Top,
                Text = "⚠  A migração copia os dados — a instalação local não é alterada. Expanda cada artefacto (⌄) para escolher itens específicos.",
                Appearance = { BackColor = Color.FromArgb(255, 243, 205), ForeColor = Color.FromArgb(110, 80, 20) },
                AutoSizeMode = LabelAutoSizeMode.Vertical,
                Padding = new Padding(10)
            };
            warning.Appearance.Options.UseBackColor = true;
            warning.Appearance.Options.UseForeColor = true;

            // NOTE: with Dock = Top, the control added LAST to the Controls
            // collection is the one positioned closest to the top edge. We build
            // bottom-to-top so the visual order ends up: warning, Empresas,
            // Instalação, Utilizadores, Reportes, Anexos, Opções (top to bottom).
            BuildOptionsPanel();
            BuildAnexosCard();
            BuildReportesCard();
            BuildUtilizadoresCard();
            BuildInstalacaoCard();
            BuildEmpresasCard();

            _scroll.Controls.Add(warning);

            _session.Data.ArtifactsReloaded += (s, e) =>
            {
                _reportsCard.SetCompanyCodes(_session.Data.CompanyCodes);
                _attachmentsCard.SetCompanyCodes(_session.Data.CompanyCodes);
                _attachmentsCard.SetAttachmentsFolder(_session.Erp.AttachmentsFolder, _session.Erp.AttachmentsWithoutFile);
            };
        }

        private void BuildEmpresasCard()
        {
            var card = new SimpleListCard<CompanyItem>("🏢", "Empresas (BDs)", "seleccionadas", view =>
            {
                var colSel = view.Columns.AddVisible(nameof(CompanyItem.IsSelected), " ");
                colSel.Width = 30;
                colSel.ColumnEdit = new RepositoryItemCheckEdit();
                view.Columns.AddVisible(nameof(CompanyItem.DisplayLabel), "Empresa").Width = 260;
                view.Columns.AddVisible(nameof(CompanyItem.Status), "Estado").Width = 100;
            });
            card.Bind(_session.Data.Companies);
            _scroll.Controls.Add(card);
        }

        private void BuildInstalacaoCard()
        {
            var card = new SimpleListCard<InstallationItem>("⚙", "Dados da instalação", "componentes seleccionados", view =>
            {
                var colSel = view.Columns.AddVisible(nameof(InstallationItem.IsSelected), " ");
                colSel.Width = 30;
                colSel.ColumnEdit = new RepositoryItemCheckEdit();
                view.Columns.AddVisible(nameof(InstallationItem.Label), "Componente").Width = 320;
            });
            card.Bind(_session.Data.InstallationItems);
            _scroll.Controls.Add(card);
        }

        private void BuildUtilizadoresCard()
        {
            var card = new SimpleListCard<UserItem>("👥", "Utilizadores", "seleccionados", view =>
            {
                var colSel = view.Columns.AddVisible(nameof(UserItem.IsSelected), " ");
                colSel.Width = 30;
                colSel.ColumnEdit = new RepositoryItemCheckEdit();
                view.Columns.AddVisible(nameof(UserItem.DisplayLabel), "Utilizador").Width = 260;
                view.Columns.AddVisible(nameof(UserItem.CegidBadge), "Cegid ID").Width = 110;

                view.RowCellStyle += (s, e) =>
                {
                    var row = view.GetRow(e.RowHandle) as UserItem;
                    if (row != null && !row.HasCegidId && e.Column.FieldName == nameof(UserItem.CegidBadge))
                        e.Appearance.ForeColor = Color.FromArgb(180, 120, 0);
                };
            });
            card.Bind(_session.Data.Users);
            _scroll.Controls.Add(card);
        }

        private void BuildReportesCard()
        {
            _reportsCard = new ReportsCard();
            var card = _reportsCard;
            card.Bind(_session.Data.Reports);
            _scroll.Controls.Add(card);
        }

        private void BuildAnexosCard()
        {
            _attachmentsCard = new AttachmentsCard();
            var card = _attachmentsCard;
            card.Bind(_session.Data.Attachments);
            _scroll.Controls.Add(card);
        }

        private void BuildOptionsPanel()
        {
            var group = new GroupControl { Dock = DockStyle.Top, Text = "Opções de migração", Height = 140 };
            var chkIntegrity = new CheckEdit { Text = "Verificar integridade dos dados antes de migrar", Dock = DockStyle.Top, Checked = true };
            var chkBackup = new CheckEdit { Text = "Criar backup automático na origem antes de iniciar", Dock = DockStyle.Top, Checked = true };
            var chkDryRun = new CheckEdit { Text = "Modo de teste — dry-run (simula sem escrever no destino)", Dock = DockStyle.Top };
            var chkIgnore = new CheckEdit { Text = "Ignorar erros não críticos e continuar", Dock = DockStyle.Top };

            chkIntegrity.CheckedChanged += (s, e) => _session.VerifyIntegrity = chkIntegrity.Checked;
            chkBackup.CheckedChanged += (s, e) => _session.AutoBackup = chkBackup.Checked;
            chkDryRun.CheckedChanged += (s, e) => _session.DryRun = chkDryRun.Checked;
            chkIgnore.CheckedChanged += (s, e) => _session.IgnoreNonCriticalErrors = chkIgnore.Checked;

            group.Controls.Add(chkIgnore);
            group.Controls.Add(chkDryRun);
            group.Controls.Add(chkBackup);
            group.Controls.Add(chkIntegrity);

            _scroll.Controls.Add(group);
        }
    }
}
