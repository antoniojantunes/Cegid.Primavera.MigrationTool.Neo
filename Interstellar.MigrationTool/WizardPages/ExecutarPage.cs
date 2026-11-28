using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.XtraWizard;
using Interstellar.MigrationTool.Controls;
using Interstellar.MigrationTool.Models;
using Interstellar.MigrationTool.Services;

namespace Interstellar.MigrationTool.WizardPages
{
    /// <summary>Passo "Executar": corre a migração (simulada), com estado geral, progresso por artefacto e registo.</summary>
    public class ExecutarPage : WizardPage
    {
        private static readonly Color Ok = Color.FromArgb(40, 140, 70);
        private static readonly Color Gray = Color.FromArgb(120, 120, 120);
        private static readonly Color Blue = UiKit.Blue;
        private static readonly Color Warn = Color.FromArgb(190, 120, 0);
        private static readonly Color Bad = Color.FromArgb(200, 50, 50);

        private class StepUi
        {
            public ProgressBarControl Bar;
            public Label Status;
        }

        private readonly MigrationSession _session;
        private readonly RichTextBox _log;
        private readonly SimpleButton _btnStart;
        private readonly SimpleButton _btnExport;
        private readonly SimpleButton _btnOpen;
        private readonly Label _lblState;
        private readonly Label _lblDetail;
        private readonly ProgressBarControl _overall;
        private readonly Dictionary<string, StepUi> _steps = new Dictionary<string, StepUi>();
        private bool _running;

        private static readonly (string Key, string Title)[] StepDefs =
        {
            ("empresas", "Empresas (BDs)"),
            ("instalacao", "Dados da instalação"),
            ("utilizadores", "Utilizadores"),
            ("reportes", "Reportes customizados"),
            ("anexos", "Anexos"),
        };

        public ExecutarPage(MigrationSession session)
        {
            _session = session;
            Name = "wizardPageExecutar";
            Text = "Executar";
            DescriptionText = "Acompanhe o progresso do envio para o storage intermédio Cegid Cloud";
            Padding = new Padding(8, 8, 8, 0);

            // ---- estado geral ------------------------------------------------------------
            _lblState = new Label { Dock = DockStyle.Top, Height = 28, Font = new Font("Segoe UI", 12F, FontStyle.Bold), Text = "Pronto para iniciar" };
            _lblDetail = new Label { Dock = DockStyle.Top, Height = 22, ForeColor = Gray, Text = "Reveja o resumo e carregue em \"Iniciar migração\"." };
            _overall = new ProgressBarControl { Dock = DockStyle.Top, Height = 22 };
            _overall.Properties.Minimum = 0;
            _overall.Properties.Maximum = 100;
            _overall.Properties.ShowTitle = true;
            _overall.Properties.ProgressViewStyle = DevExpress.XtraEditors.Controls.ProgressViewStyle.Solid;

            var head = new Panel { Dock = DockStyle.Top, Height = 84, Padding = new Padding(4, 4, 4, 4) };
            head.Controls.Add(_overall);
            head.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 4 });
            head.Controls.Add(_lblDetail);
            head.Controls.Add(_lblState);

            // ---- progresso por artefacto -------------------------------------------------
            var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = StepDefs.Length, Padding = new Padding(8, 6, 8, 4) };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 210));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
            for (int i = 0; i < StepDefs.Length; i++)
            {
                table.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
                var title = new Label { Text = StepDefs[i].Title, Anchor = AnchorStyles.Left, AutoSize = true };
                var bar = new ProgressBarControl { Dock = DockStyle.Fill, Margin = new Padding(0, 5, 10, 5) };
                bar.Properties.Minimum = 0;
                bar.Properties.Maximum = 100;
                bar.Properties.ShowTitle = false;
                bar.Properties.ProgressViewStyle = DevExpress.XtraEditors.Controls.ProgressViewStyle.Solid;
                var status = new Label { Text = "Pendente", Anchor = AnchorStyles.Left, AutoSize = true, ForeColor = Gray };
                _steps[StepDefs[i].Key] = new StepUi { Bar = bar, Status = status };
                table.Controls.Add(title, 0, i);
                table.Controls.Add(bar, 1, i);
                table.Controls.Add(status, 2, i);
            }
            var grpProgress = UiKit.Group("Progresso por artefacto", 28 + StepDefs.Length * 30 + 18);
            grpProgress.Controls.Add(table);

            // ---- registo -----------------------------------------------------------------
            _log = new RichTextBox
            {
                Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, WordWrap = false,
                Font = new Font("Consolas", 9F), BackColor = Color.FromArgb(24, 26, 30), ForeColor = Color.FromArgb(205, 210, 215),
                ScrollBars = RichTextBoxScrollBars.Vertical,
            };
            var grpLog = UiKit.Group("Registo", 0);
            grpLog.Dock = DockStyle.Fill;
            grpLog.Controls.Add(_log);

            // ---- botões ------------------------------------------------------------------
            _btnStart = new SimpleButton { Text = "Iniciar migração", Dock = DockStyle.Right, Width = 160 };
            _btnStart.Appearance.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            _btnExport = new SimpleButton { Text = "Exportar relatório…", Dock = DockStyle.Left, Width = 160, Enabled = false };
            _btnOpen = new SimpleButton { Text = "Abrir pasta", Dock = DockStyle.Left, Width = 120, Enabled = false };
            _btnStart.Click += async (s, e) => await RunMigrationAsync();
            _btnExport.Click += BtnExport_Click;
            _btnOpen.Click += (s, e) =>
            {
                if (!string.IsNullOrEmpty(_lastFolder) && System.IO.Directory.Exists(_lastFolder))
                    System.Diagnostics.Process.Start("explorer.exe", "\"" + _lastFolder + "\"");
            };
            var footer = new Panel { Dock = DockStyle.Bottom, Height = 42, Padding = new Padding(0, 8, 0, 4) };
            footer.Controls.Add(_btnStart);
            footer.Controls.Add(new Panel { Dock = DockStyle.Left, Width = 8 });
            footer.Controls.Add(_btnOpen);
            footer.Controls.Add(_btnExport);

            Controls.Add(grpLog);
            Controls.Add(footer);
            Controls.Add(grpProgress);
            Controls.Add(head);
        }

        // ---- execução real para a pasta de testes ------------------------------------------

        private System.Threading.CancellationTokenSource _cts;
        private string _lastFolder;

        private async Task RunMigrationAsync()
        {
            // segundo clique durante a execução = parar
            if (_running) { _cts?.Cancel(); _btnStart.Enabled = false; return; }

            if (!ValidateBeforeRun()) return;

            _running = true;
            _cts = new System.Threading.CancellationTokenSource();
            _btnStart.Text = "Parar";
            _btnExport.Enabled = false;
            _btnOpen.Enabled = false;
            _log.Clear();
            foreach (var s in _steps.Values) { s.Bar.Position = 0; SetStatus(s, "Pendente", Gray); }
            _overall.Position = 0;
            SetState("A migrar…", Blue, $"Destino: {_session.SelectedSubscription?.Name ?? "(nenhuma subscrição)"} · pasta de testes: {_session.TargetFolder}");

            MigrationResult result = null;
            try
            {
                var runner = new MigrationRunner(_session);
                runner.Prepare(); // resolve bases de dados e ligações (thread da interface)
                runner.Log += line => OnUi(() => AppendLog(line));
                runner.Overall += pct => OnUi(() => _overall.Position = Math.Min(100, Math.Max(0, pct)));
                runner.Progress += (key, pct, status) => OnUi(() =>
                {
                    if (!_steps.TryGetValue(key, out var ui)) return;
                    ui.Bar.Position = pct;
                    var color = status == "Concluído" ? Ok : status == "Com erros" ? Bad : status == "Sem itens" ? Gray : Blue;
                    SetStatus(ui, status, color);
                    if (status == "A decorrer…") SetState("A migrar…", Blue, StepDefs.First(d => d.Key == key).Title);
                });

                result = await runner.RunAsync(_cts.Token);
            }
            catch (Exception ex)
            {
                AppendLog("[ERRO] " + ex.Message);
                result = new MigrationResult { Errors = 1 };
            }

            _lastFolder = result?.Folder;
            if (result != null && result.Cancelled)
                SetState("Migração cancelada", Warn, "O que já foi copiado ficou na pasta de testes.");
            else if (result != null && result.Success)
            {
                _overall.Position = 100;
                SetState("Migração concluída", Ok,
                    $"{SizeFormat.Format(result.Bytes)} copiados para a pasta de testes. Será enviado um email para {_session.NotificationEmail} quando a infraestrutura Cegid Neo concluir a passagem para a subscrição.");
            }
            else
                SetState("Concluída com erros", Bad, $"{result?.Errors ?? 1} erro(s) — consulte o registo.");

            _btnExport.Enabled = true;
            _btnOpen.Enabled = !string.IsNullOrEmpty(_lastFolder) && System.IO.Directory.Exists(_lastFolder);
            _btnStart.Text = "Repetir migração";
            _btnStart.Enabled = true;
            _cts.Dispose();
            _cts = null;
            _running = false;
        }

        private bool ValidateBeforeRun()
        {
            var review = _session.NotificationEmail;
            if (string.IsNullOrWhiteSpace(review))
            {
                XtraMessageBox.Show("Falta o email de notificação. Volte ao passo \"Revisão\" e indique-o.", "Email em falta",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            if (!_session.Erp.IsConnected)
            {
                XtraMessageBox.Show("A sessão Primavera já não está activa. Volte ao passo de autenticação local.", "Sessão Primavera",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            return true;
        }

        private void OnUi(Action action)
        {
            if (IsDisposed) return;
            var host = _log;
            if (host.InvokeRequired) host.BeginInvoke(action); else action();
        }
        private void SetState(string state, Color color, string detail)
        {
            _lblState.Text = state;
            _lblState.ForeColor = color;
            _lblDetail.Text = detail;
        }

        private static void SetStatus(StepUi ui, string text, Color color)
        {
            ui.Status.Text = text;
            ui.Status.ForeColor = color;
        }

        private static readonly Color LogOk = Color.FromArgb(110, 200, 120);
        private static readonly Color LogWarn = Color.FromArgb(240, 190, 80);
        private static readonly Color LogError = Color.FromArgb(240, 100, 100);
        private static readonly Color LogInfo = Color.FromArgb(180, 190, 200);

        private void AppendLog(string line)
        {
            if (_log.InvokeRequired) { _log.Invoke(new Action(() => AppendLog(line))); return; }

            Color color = line.StartsWith("[OK]") ? LogOk
                : line.StartsWith("[WARN]") ? LogWarn
                : line.StartsWith("[ERRO]") ? LogError
                : LogInfo;

            _log.SelectionStart = _log.TextLength;
            _log.SelectionLength = 0;
            _log.SelectionColor = LogInfo;
            _log.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  ");
            _log.SelectionColor = color;
            _log.AppendText(line + Environment.NewLine);
            _log.SelectionStart = _log.TextLength;
            _log.ScrollToCaret();
        }

        private void BtnExport_Click(object sender, EventArgs e)
        {
            using (var dlg = new SaveFileDialog { Filter = "Ficheiro de texto (*.txt)|*.txt", FileName = "relatorio-migracao.txt" })
            {
                if (dlg.ShowDialog() == DialogResult.OK)
                    System.IO.File.WriteAllText(dlg.FileName, _log.Text);
            }
        }
    }
}
