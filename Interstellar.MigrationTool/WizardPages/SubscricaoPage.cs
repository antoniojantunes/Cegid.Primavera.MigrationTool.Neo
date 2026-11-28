using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Repository;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Columns;
using DevExpress.XtraGrid.Views.Grid;
using DevExpress.XtraWizard;
using Interstellar.MigrationTool.Controls;
using Interstellar.MigrationTool.Models;
using Interstellar.MigrationTool.Services;

namespace Interstellar.MigrationTool.WizardPages
{
    /// <summary>Step 1 — Cegid Account authentication + destination Interstellar subscription selection.</summary>
    public class SubscricaoPage : WizardPage
    {
        private readonly MigrationSession _session;
        private LabelControl _lblAuthStatus;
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
            var grpAuth = UiKit.Group("Cegid Account", 96);
            _lblAuthStatus = new LabelControl
            {
                Dock = DockStyle.Fill,
                AutoSizeMode = LabelAutoSizeMode.None,
                Text = "● Não autenticado — a autenticação é feita no browser (Cegid Account).",
                Appearance = { ForeColor = Color.Gray, TextOptions = { VAlignment = DevExpress.Utils.VertAlignment.Center } }
            };
            _btnLoad = new SimpleButton { Text = "Autenticar com Cegid Account", Dock = DockStyle.Right, Width = 220 };
            _btnLoad.Click += BtnLoad_Click;

            var authRow = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8, 6, 8, 6) };
            authRow.Controls.Add(_lblAuthStatus);
            authRow.Controls.Add(_btnLoad);
            grpAuth.Controls.Add(authRow);

            var grpSubs = UiKit.Group("Subscrições disponíveis", 0);
            grpSubs.Dock = DockStyle.Fill;
            _grid = new GridControl { Dock = DockStyle.Fill, DataSource = _session.Data.Subscriptions };
            _grid.ForceInitialize();
            _view = _grid.MainView as GridView;
            _view.OptionsView.ShowGroupPanel = false;
            _view.OptionsSelection.EnableAppearanceFocusedCell = false;
            _view.OptionsBehavior.Editable = true;

            var colSel = _view.Columns.AddVisible(nameof(SubscriptionItem.IsSelected), " ");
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
            Padding = new Padding(8, 8, 8, 0);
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

        private CancellationTokenSource _authCts;

        private void SetAuthStatus(string text, Color color)
        {
            _lblAuthStatus.Text = text;
            _lblAuthStatus.Appearance.ForeColor = color;
        }

        private async void BtnLoad_Click(object sender, EventArgs e)
        {
            // segundo clique durante a espera = cancelar
            if (_authCts != null)
            {
                _authCts.Cancel();
                return;
            }

            _session.IsCegidAuthenticated = false;
            _session.CegidToken = null;

            _authCts = new CancellationTokenSource();
            _btnLoad.Text = "Cancelar";
            try
            {
                SetAuthStatus("● A contactar o Cegid Account…", Color.Gray);
                var device = await _session.CegidAuth.StartAsync();
                SetAuthStatus($"● Conclua a autenticação no browser. Código de confirmação: {device.UserCode}", Color.FromArgb(0, 90, 160));

                var token = await _session.CegidAuth.WaitForTokenAsync(device, _authCts.Token);

                _session.CegidToken = token;
                _session.IsCegidAuthenticated = true;
                var who = !string.IsNullOrEmpty(token.Email) ? token.Email : token.DisplayName;

                SetAuthStatus("● A obter as subscrições…", Color.Gray);
                var subscriptions = await _session.CegidAuth.GetSubscriptionsAsync(token, _authCts.Token);

                _session.SelectedSubscription = null;
                var list = _session.Data.Subscriptions;
                list.RaiseListChangedEvents = false;
                list.Clear();
                foreach (var sub in subscriptions) list.Add(sub);
                list.RaiseListChangedEvents = true;
                list.ResetBindings();
                UpdateDetails();

                SetAuthStatus($"● Autenticado no Cegid Account{(string.IsNullOrEmpty(who) ? string.Empty : " — " + who)} · {subscriptions.Count} subscrições",
                    Color.FromArgb(40, 140, 70));
                _grid.RefreshDataSource();
            }
            catch (OperationCanceledException)
            {
                SetAuthStatus("● Autenticação cancelada", Color.Gray);
            }
            catch (Exception ex)
            {
                SetAuthStatus("● Falha na autenticação", Color.FromArgb(200, 50, 50));
                XtraMessageBox.Show(ex.Message, "Cegid Account", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                _authCts.Dispose();
                _authCts = null;
                _btnLoad.Text = _session.IsCegidAuthenticated ? "Autenticar novamente" : "Autenticar com Cegid Account";
            }
        }

        private void UpdateDetails()
        {
            var sub = _session.SelectedSubscription;
            _lblDetails.Text = sub == null
                ? string.Empty
                : $"Subscrição: {sub.Name}   |   Chave: {sub.Id}";
        }
    }
}
