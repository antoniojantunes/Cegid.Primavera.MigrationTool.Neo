using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Repository;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Columns;
using DevExpress.XtraGrid.Views.Grid;
using DevExpress.XtraWizard;
using Interstellar.MigrationTool.Models;
using Interstellar.MigrationTool.Services;

namespace Interstellar.MigrationTool.WizardPages
{
    /// <summary>Step 1 — Cegid Account authentication + destination Interstellar subscription selection.</summary>
    public class SubscricaoPage : WizardPage
    {
        private readonly MigrationSession _session;
        private TextEdit _txtEmail, _txtPassword;
        private SimpleButton _btnLoad;
        private GridControl _grid;
        private GridView _view;
        private LabelControl _lblDetails;

        public SubscricaoPage(MigrationSession session)
        {
            _session = session;
            Name = "wizardPageSubscricaoDestino";
            Text = "Subscrição destino";
            DescriptionText = "Autentique-se com o Cegid Account e seleccione a subscrição Interstellar destino";

            BuildLayout();
        }

        private void BuildLayout()
        {
            var grpAuth = new GroupControl { Dock = DockStyle.Top, Text = "Cegid Account", Height = 150 };
            _txtEmail = new TextEdit { Dock = DockStyle.Top };
            _txtPassword = new TextEdit { Dock = DockStyle.Top, Properties = { UseSystemPasswordChar = true } };
            _btnLoad = new SimpleButton { Text = "Carregar subscrições", Dock = DockStyle.Top, Height = 30 };
            _btnLoad.Click += BtnLoad_Click;

            grpAuth.Controls.Add(_btnLoad);
            grpAuth.Controls.Add(Labeled("Password", _txtPassword));
            grpAuth.Controls.Add(Labeled("Email", _txtEmail));

            var grpSubs = new GroupControl { Dock = DockStyle.Fill, Text = "Subscrições disponíveis" };
            _grid = new GridControl { Dock = DockStyle.Fill, DataSource = _session.Data.Subscriptions };
            _grid.ForceInitialize();
            _view = _grid.MainView as GridView;
            _view.OptionsView.ShowGroupPanel = false;
            _view.OptionsSelection.EnableAppearanceFocusedCell = false;
            _view.OptionsBehavior.Editable = true;

            var colSel = _view.Columns.AddVisible(nameof(SubscriptionItem.IsSelected), string.Empty);
            colSel.Width = 30;
            colSel.ColumnEdit = new RepositoryItemCheckEdit();
            _view.Columns.AddVisible(nameof(SubscriptionItem.Id), "Identificador").Width = 140;
            _view.Columns.AddVisible(nameof(SubscriptionItem.Name), "Nome").Width = 220;
            _view.Columns.AddVisible(nameof(SubscriptionItem.Status), "Estado").Width = 100;
            _view.Columns.AddVisible(nameof(SubscriptionItem.Region), "Região").Width = 130;

            // enforce single-selection: checking one subscription unchecks the others
            _view.CellValueChanged += (s, e) =>
            {
                if (e.Column.FieldName != nameof(SubscriptionItem.IsSelected)) return;
                var changed = _view.GetRow(e.RowHandle) as SubscriptionItem;
                if (changed == null || !changed.IsSelected) { UpdateDetails(); return; }
                foreach (var sub in _session.Data.Subscriptions.Where(x => x != changed))
                    sub.IsSelected = false;
                _session.SelectedSubscription = changed;
                _grid.RefreshDataSource();
                UpdateDetails();
            };

            _lblDetails = new LabelControl { Dock = DockStyle.Bottom, Height = 60, Text = string.Empty, AutoSizeMode = LabelAutoSizeMode.Vertical };

            grpSubs.Controls.Add(_lblDetails);
            grpSubs.Controls.Add(_grid);

            Controls.Add(grpSubs);
            Controls.Add(grpAuth);
        }

        private static Panel Labeled(string label, Control editor)
        {
            var wrap = new Panel { Dock = DockStyle.Top, Height = 48, Padding = new Padding(6, 2, 6, 2) };
            editor.Dock = DockStyle.Bottom;
            var lbl = new LabelControl { Text = label, Dock = DockStyle.Top, Height = 16 };
            wrap.Controls.Add(editor);
            wrap.Controls.Add(lbl);
            return wrap;
        }

        private void BtnLoad_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_txtEmail.Text))
            {
                XtraMessageBox.Show("Indique o email do Cegid Account.", "Cegid Account", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            _session.IsCegidAuthenticated = true;
            _grid.RefreshDataSource();
            XtraMessageBox.Show($"{_session.Data.Subscriptions.Count} subscrições carregadas.", "Cegid Account",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void UpdateDetails()
        {
            var sub = _session.SelectedSubscription;
            _lblDetails.Text = sub == null
                ? string.Empty
                : $"Endpoint: api.{sub.Id.ToLower()}.interstellar.cegid.com   |   Plano: Enterprise   |   Capacidade disponível: 82%";
        }
    }
}
