using System;
using System.Drawing;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraWizard;
using Interstellar.MigrationTool.Controls;
using Interstellar.MigrationTool.Services;

namespace Interstellar.MigrationTool.WizardPages
{
    /// <summary>
    /// Step 0 — autenticação local na instalação Primavera v10 (apenas autenticação standard),
    /// requer utilizador com perfil Administrador de Sistema. Após autenticar, carrega os artefactos.
    /// </summary>
    public class AuthLocalPage : WizardPage
    {
        private readonly MigrationSession _session;

        private ComboBoxEdit _cmbInstance, _cmbLine;
        private TextEdit _txtVersion;
        private TextEdit _txtUser, _txtPassword;
        private LabelControl _lblStatus;
        private SimpleButton _btnConfirm;
        private CheckEdit _chkWinAuth;

        public AuthLocalPage(MigrationSession session)
        {
            _session = session;
            Name = "wizardPageAuthLocal";
            Text = "Autenticação local";
            DescriptionText = "Requer utilizador com perfil Administrador de Sistema para acesso completo à instalação";

            BuildLayout();
        }

        private void BuildLayout()
        {
            // Instalação Primavera ---------------------------------------------------------
            _cmbLine = new ComboBoxEdit();
            _cmbLine.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
            foreach (var line in PrimaveraEnvironment.GetLines()) _cmbLine.Properties.Items.Add(line);

            _cmbInstance = new ComboBoxEdit();
            _cmbInstance.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
            _cmbInstance.SelectedIndexChanged += (s, e) => _session.Instance = _cmbInstance.Text;

            _cmbLine.SelectedIndexChanged += (s, e) => LoadInstances();
            _cmbLine.SelectedIndex = 0;

            _txtVersion = new TextEdit { ReadOnly = true, Text = _session.DetectedVersion };

            var grpInstance = UiKit.Group("Instalação Primavera", 154);
            grpInstance.Controls.Add(UiKit.Form(
                ("Linha de produto", _cmbLine),
                ("Instância", _cmbInstance),
                ("Versão detectada", _txtVersion)));

            // Credenciais -------------------------------------------------------------------
            _txtUser = new TextEdit();
            _txtPassword = new TextEdit();
            _txtPassword.Properties.UseSystemPasswordChar = true;
            _txtPassword.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) BtnConfirm_Click(s, EventArgs.Empty);
            };

            _lblStatus = new LabelControl
            {
                Text = "● Não autenticado",
                Dock = DockStyle.Fill,
                AutoSizeMode = LabelAutoSizeMode.None,
                Appearance = { ForeColor = Color.Gray, TextOptions = { VAlignment = DevExpress.Utils.VertAlignment.Center } }
            };
            _btnConfirm = new SimpleButton { Text = "Confirmar", Dock = DockStyle.Right, Width = 120 };
            _btnConfirm.Click += BtnConfirm_Click;

            var statusRow = new Panel { Dock = DockStyle.Bottom, Height = 36, Padding = new Padding(6, 4, 6, 4) };
            statusRow.Controls.Add(_lblStatus);
            statusRow.Controls.Add(_btnConfirm);

            // como no GotoPeople: "Usar Autenticação Windows" preenche o utilizador Windows e desactiva os campos
            _chkWinAuth = new CheckEdit { Text = "Usar Autenticação Windows", Dock = DockStyle.Top, Margin = new Padding(0) };
            _chkWinAuth.CheckedChanged += (s, e) => OnWindowsAuthChanged();
            var winRow = new Panel { Dock = DockStyle.Top, Height = 28, Padding = new Padding(6, 4, 6, 0) };
            winRow.Controls.Add(_chkWinAuth);

            var grpAuth = UiKit.Group("Credenciais", 182);
            grpAuth.Controls.Add(UiKit.Form(("Utilizador", _txtUser), ("Password", _txtPassword)));
            grpAuth.Controls.Add(winRow);
            grpAuth.Controls.Add(statusRow);

            Padding = new Padding(8, 8, 8, 0);
            Controls.Add(grpAuth);
            Controls.Add(grpInstance);
        }
        private bool WindowsAuth => _chkWinAuth != null && _chkWinAuth.Checked;

        private void OnWindowsAuthChanged()
        {
            if (WindowsAuth)
            {
                _txtUser.Text = Environment.UserName;
                _txtPassword.Text = string.Empty;
            }
            _txtUser.Enabled = !WindowsAuth;
            _txtPassword.Enabled = !WindowsAuth;
        }

        private PrimaveraLineInfo SelectedLineInfo() => _cmbLine.SelectedItem as PrimaveraLineInfo;

        private void LoadInstances()
        {
            _cmbInstance.Properties.Items.Clear();
            var info = SelectedLineInfo();
            if (info == null) return;
            foreach (var instance in info.Instances) _cmbInstance.Properties.Items.Add(instance);
            _cmbInstance.SelectedIndex = 0;
        }
        private void SetStatus(string text, Color color)
        {
            _lblStatus.Text = text;
            _lblStatus.Appearance.ForeColor = color;
            _lblStatus.Refresh();
        }

        /// <summary>Utilizador e password já preenchidos (permite autenticar automaticamente ao avançar).</summary>
        public bool HasCredentials =>
            WindowsAuth || (!string.IsNullOrWhiteSpace(_txtUser.Text) && !string.IsNullOrEmpty(_txtPassword.Text));

        private void BtnConfirm_Click(object sender, EventArgs e) => Authenticate();

        /// <summary>Autentica na instalação Primavera e carrega os artefactos. Devolve true se ficou autenticado.</summary>
        public bool Authenticate()
        {
            bool windows = WindowsAuth;
            string username = windows ? Environment.UserName : _txtUser.Text?.Trim();
            string password = windows ? string.Empty : _txtPassword.Text ?? string.Empty;

            if (!windows && string.IsNullOrWhiteSpace(username))
            {
                XtraMessageBox.Show("Indique o utilizador para continuar.", "Autenticação",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            _session.IsLocalAuthenticated = false;
            _session.Instance = _cmbInstance.Text;
            _session.Line = SelectedLineInfo().Line;

            var previousCursor = Cursor.Current;
            _btnConfirm.Enabled = false;
            Cursor.Current = Cursors.WaitCursor;
            try
            {
                SetStatus("● A autenticar…", Color.Gray);
                var login = _session.Erp.Login(_session.Instance, _session.Line, username, password, windows);

                if (!login.IsSystemAdministrator)
                {
                    _session.Erp.Close();
                    SetStatus("● Acesso negado — perfil insuficiente", Color.FromArgb(200, 50, 50));
                    XtraMessageBox.Show(
                        "O utilizador tem de ter o perfil Administrador de Sistema para aceder a todos os artefactos da instalação.",
                        "Perfil insuficiente", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return false;
                }

                _session.Erp.LoadArtifacts(_session.Data, text => SetStatus("● " + text, Color.Gray));

                _session.IsLocalAuthenticated = true;
                _session.LocalUsername = login.UserCode;
                _session.LocalProfile = "Administrador de Sistema";
                _session.DetectedVersion = PrimaveraEnvironment.GetVersionLabel();
                _txtVersion.Text = _session.DetectedVersion;

                SetStatus($"● Autenticado{(windows ? " (Windows)" : string.Empty)} — {login.UserCode} · {_session.LocalProfile} · {_session.Instance} · " +
                          $"{_session.CompanyCountDetected} empresas", Color.FromArgb(40, 140, 70));
                return true;
            }
            catch (Exception ex)
            {
                _session.Erp.Close();
                SetStatus("● Falha na autenticação", Color.FromArgb(200, 50, 50));
                XtraMessageBox.Show(ex.Message, "Autenticação Primavera", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
            finally
            {
                _btnConfirm.Enabled = true;
                Cursor.Current = previousCursor;
            }
        }
    }
}
