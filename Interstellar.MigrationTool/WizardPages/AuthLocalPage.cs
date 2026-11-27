using System;
using System.Drawing;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraWizard;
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
            var grpInstance = new GroupControl { Dock = DockStyle.Top, Text = "Instância Primavera", Height = 100 };
            var tbl1 = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3 };
            for (int i = 0; i < 3; i++) tbl1.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));

            _cmbLine = new ComboBoxEdit { Dock = DockStyle.Fill };
            _cmbLine.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
            foreach (var line in PrimaveraEnvironment.GetLines()) _cmbLine.Properties.Items.Add(line);

            _cmbInstance = new ComboBoxEdit { Dock = DockStyle.Fill };
            _cmbInstance.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
            _cmbInstance.SelectedIndexChanged += (s, e) => _session.Instance = _cmbInstance.Text;

            _cmbLine.SelectedIndexChanged += (s, e) => LoadInstances();
            _cmbLine.SelectedIndex = 0;

            _txtVersion = new TextEdit { Dock = DockStyle.Fill, ReadOnly = true, Text = _session.DetectedVersion };

            tbl1.Controls.Add(LabeledField("Instância", _cmbInstance), 0, 0);
            tbl1.Controls.Add(LabeledField("Linha de produto", _cmbLine), 1, 0);
            tbl1.Controls.Add(LabeledField("Versão detectada", _txtVersion), 2, 0);
            grpInstance.Controls.Add(tbl1);

            var grpAuth = new GroupControl { Dock = DockStyle.Top, Text = "Autenticação standard", Height = 220 };

            var pnlStandard = new PanelControl { Dock = DockStyle.Top, Height = 110, BorderStyle = BorderStyles.NoBorder };
            _txtUser = new TextEdit { Dock = DockStyle.Top };
            _txtPassword = new TextEdit { Dock = DockStyle.Top };
            _txtPassword.Properties.UseSystemPasswordChar = true;
            _txtPassword.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) BtnConfirm_Click(s, EventArgs.Empty);
            };
            pnlStandard.Controls.Add(LabeledField("Password", _txtPassword));
            pnlStandard.Controls.Add(LabeledField("Utilizador", _txtUser));

            var footer = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = 36, ColumnCount = 2 };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
            _lblStatus = new LabelControl { Text = "● Não autenticado", Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None, Appearance = { ForeColor = Color.Gray } };
            _btnConfirm = new SimpleButton { Text = "Confirmar", Dock = DockStyle.Fill };
            _btnConfirm.Click += BtnConfirm_Click;
            footer.Controls.Add(_lblStatus, 0, 0);
            footer.Controls.Add(_btnConfirm, 1, 0);

            grpAuth.Controls.Add(footer);
            grpAuth.Controls.Add(pnlStandard);

            Controls.Add(grpAuth);
            Controls.Add(grpInstance);
        }

        private static Panel LabeledField(string label, Control editor)
        {
            var wrap = new Panel { Dock = DockStyle.Top, Height = 48, Padding = new Padding(6, 2, 6, 2) };
            editor.Dock = DockStyle.Bottom;
            var lbl = new LabelControl { Text = label, Dock = DockStyle.Top, Height = 16 };
            wrap.Controls.Add(editor);
            wrap.Controls.Add(lbl);
            return wrap;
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

        private void BtnConfirm_Click(object sender, EventArgs e)
        {
            string username = _txtUser.Text?.Trim();
            string password = _txtPassword.Text ?? string.Empty;

            if (string.IsNullOrWhiteSpace(username))
            {
                XtraMessageBox.Show("Indique o utilizador para continuar.", "Autenticação",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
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
                var login = _session.Erp.Login(_session.Instance, _session.Line, username, password);

                if (!login.IsSystemAdministrator)
                {
                    _session.Erp.Close();
                    SetStatus("● Acesso negado — perfil insuficiente", Color.FromArgb(200, 50, 50));
                    XtraMessageBox.Show(
                        "O utilizador tem de ter o perfil Administrador de Sistema para aceder a todos os artefactos da instalação.",
                        "Perfil insuficiente", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                _session.Erp.LoadArtifacts(_session.Data, text => SetStatus("● " + text, Color.Gray));

                _session.IsLocalAuthenticated = true;
                _session.LocalUsername = login.UserCode;
                _session.LocalProfile = "Administrador de Sistema";
                _session.DetectedVersion = PrimaveraEnvironment.GetVersionLabel();
                _txtVersion.Text = _session.DetectedVersion;

                SetStatus($"● Autenticado — {login.UserCode} · {_session.LocalProfile} · {_session.Instance} · " +
                          $"{_session.CompanyCountDetected} empresas", Color.FromArgb(40, 140, 70));
            }
            catch (Exception ex)
            {
                _session.Erp.Close();
                SetStatus("● Falha na autenticação", Color.FromArgb(200, 50, 50));
                XtraMessageBox.Show(ex.Message, "Autenticação Primavera", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                _btnConfirm.Enabled = true;
                Cursor.Current = previousCursor;
            }
        }
    }
}
