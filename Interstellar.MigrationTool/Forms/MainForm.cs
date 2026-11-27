using System;
using System.Drawing;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.XtraWizard;
using Interstellar.MigrationTool.Services;
using Interstellar.MigrationTool.WizardPages;

namespace Interstellar.MigrationTool.Forms
{
    /// <summary>
    /// Shell window: hosts the DevExpress WizardControl with the five migration
    /// steps, plus a thin status footer (connection state), equivalent to the
    /// top bar / footer of the HTML prototype.
    /// </summary>
    public class MainForm : XtraForm
    {
        private readonly MigrationSession _session = new MigrationSession();
        private readonly WizardControl _wizard = new WizardControl();
        private readonly LabelControl _lblLocalStatus;
        private readonly LabelControl _lblCloudStatus;

        private AuthLocalPage _pageAuth;
        private SubscricaoPage _pageSub;
        private ArtefactosPage _pageArtefactos;
        private RevisaoPage _pageRevisao;
        private ExecutarPage _pageExecutar;

        public MainForm()
        {
            Text = "Interstellar — Migration Tool v1.0 (Primavera → Interstellar)";
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(1280, 860);
            MinimumSize = new Size(1100, 760);
            IconOptions.ShowIcon = false;

            var footer = new PanelControl { Dock = DockStyle.Bottom, Height = 28, BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.Simple };
            _lblLocalStatus = new LabelControl { Text = "● Local: não autenticado", Dock = DockStyle.Left, Appearance = { ForeColor = Color.Gray }, Padding = new Padding(8, 0, 0, 0) };
            _lblCloudStatus = new LabelControl { Text = "Cloud: —", Dock = DockStyle.Right, Appearance = { ForeColor = Color.Gray }, Padding = new Padding(0, 0, 8, 0) };
            footer.Controls.Add(_lblCloudStatus);
            footer.Controls.Add(_lblLocalStatus);

            BuildWizardPages();

            _wizard.Dock = DockStyle.Fill;
            _wizard.SelectedPageChanging += Wizard_SelectedPageChanging;
            _wizard.SelectedPageChanged += Wizard_SelectedPageChanged;
            _wizard.CancelClick += (s, e) => { if (XtraMessageBox.Show("Cancelar a migração?", "Confirmar", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) Close(); };
            _wizard.FinishClick += (s, e) => Close();

            Controls.Add(_wizard);
            Controls.Add(footer);

            var statusTimer = new Timer { Interval = 500 };
            statusTimer.Tick += (s, e) => RefreshFooter();
            statusTimer.Start();
        }

        private void BuildWizardPages()
        {
            _pageAuth = new AuthLocalPage(_session);
            _pageSub = new SubscricaoPage(_session);
            _pageArtefactos = new ArtefactosPage(_session);
            _pageRevisao = new RevisaoPage(_session);
            _pageExecutar = new ExecutarPage(_session);

            _wizard.Pages.AddRange(new WizardPage[]
            {
                _pageAuth, _pageSub, _pageArtefactos, _pageRevisao, _pageExecutar
            });

            _pageExecutar.AllowBack = false; // mirrors "Executar" being a point of no easy return in the prototype
        }

        private void Wizard_SelectedPageChanging(object sender, DevExpress.XtraWizard.WizardPageChangingEventArgs e)
        {
            // Step 0 -> 1 guard: require local authentication before moving on, mirroring the HTML prototype.
            if (e.PrevPage == _pageAuth && e.Page != null && !_session.IsLocalAuthenticated && e.Direction == DevExpress.XtraWizard.Direction.Forward)
            {
                XtraMessageBox.Show("Confirme a autenticação local antes de continuar.", "Autenticação necessária",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                e.Cancel = true;
            }

            if (e.Page == _pageRevisao)
                _pageRevisao.RefreshSummary();
        }

        private void Wizard_SelectedPageChanged(object sender, DevExpress.XtraWizard.WizardPageChangedEventArgs e)
        {
            RefreshFooter();
        }

        private void RefreshFooter()
        {
            if (_session.IsLocalAuthenticated)
            {
                _lblLocalStatus.Text = $"● Local: {_session.LocalUsername} ({_session.Instance})";
                _lblLocalStatus.Appearance.ForeColor = Color.FromArgb(40, 140, 70);
            }
            else
            {
                _lblLocalStatus.Text = "● Local: não autenticado";
                _lblLocalStatus.Appearance.ForeColor = Color.Gray;
            }

            _lblCloudStatus.Text = _session.SelectedSubscription != null
                ? $"Cloud: {_session.SelectedSubscription.Id}"
                : "Cloud: —";
            _lblCloudStatus.Appearance.ForeColor = _session.SelectedSubscription != null
                ? Color.FromArgb(40, 140, 70)
                : Color.Gray;
        }
    }
}
