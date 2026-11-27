using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.XtraWizard;
using Interstellar.MigrationTool.Services;

namespace Interstellar.MigrationTool.WizardPages
{
    /// <summary>Step 5 — runs the (simulated) migration, showing per-artifact progress and a live log.</summary>
    public class ExecutarPage : WizardPage
    {
        private readonly MigrationSession _session;
        private readonly MemoEdit _log;
        private readonly SimpleButton _btnStart;
        private readonly SimpleButton _btnExport;
        private readonly Dictionary<string, ProgressBarControl> _bars = new Dictionary<string, ProgressBarControl>();
        private bool _running;

        private static readonly (string Key, string Title, string[] LogLines)[] Steps =
        {
            ("empresas", "Empresas (BDs)", new[]
            {
                "[INFO] A executar processo de conformidade (remoção de objectos SQL locais)...",
                "[INFO] A exportar esquema e dados das empresas seleccionadas...",
                "[OK] Empresas exportadas com sucesso"
            }),
            ("instalacao", "Dados da instalação", new[]
            {
                "[INFO] A exportar configuração Priempre...",
                "[INFO] A exportar perfis de utilizador e parâmetros gerais...",
                "[OK] Dados de instalação exportados"
            }),
            ("utilizadores", "Utilizadores", new[]
            {
                "[INFO] A mapear utilizadores para Cegid ID...",
                "[WARN] Utilizadores sem Cegid ID -- ignorados",
                "[OK] Utilizadores migrados com sucesso"
            }),
            ("reportes", "Reportes customizados", new[]
            {
                "[INFO] A analisar reportes .rpt seleccionados...",
                "[INFO] A converter para formato Interstellar Reports...",
                "[OK] Reportes migrados com sucesso"
            }),
            ("anexos", "Anexos", new[]
            {
                "[INFO] A indexar ficheiros seleccionados...",
                "[INFO] A enviar via HTTPS multipart stream para o storage Cegid Cloud...",
                "[INFO] A validar checksum SHA-256...",
                "[OK] Anexos transferidos -- integridade verificada"
            }),
        };

        public ExecutarPage(MigrationSession session)
        {
            _session = session;
            Name = "wizardPageExecutar";
            Text = "Executar";
            DescriptionText = "Acompanhe o progresso do envio para o storage intermédio Cegid Cloud";

            var progressPanel = new TableLayoutPanel { Dock = DockStyle.Top, Height = 190, ColumnCount = 2 };
            progressPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
            progressPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 70));
            int row = 0;
            foreach (var step in Steps)
            {
                progressPanel.RowCount++;
                var lbl = new LabelControl { Text = step.Title, Dock = DockStyle.Fill };
                var bar = new ProgressBarControl { Dock = DockStyle.Fill, Properties = { Minimum = 0, Maximum = 100, ShowTitle = true } };
                _bars[step.Key] = bar;
                progressPanel.Controls.Add(lbl, 0, row);
                progressPanel.Controls.Add(bar, 1, row);
                row++;
            }

            _log = new MemoEdit { Dock = DockStyle.Fill, ReadOnly = true, Properties = { ScrollBars = ScrollBars.Vertical } };
            _log.Properties.Appearance.Font = new Font("Consolas", 9F);
            _log.Properties.Appearance.BackColor = Color.FromArgb(24, 26, 30);
            _log.Properties.Appearance.ForeColor = Color.FromArgb(210, 220, 210);
            _log.Properties.Appearance.Options.UseBackColor = true;
            _log.Properties.Appearance.Options.UseForeColor = true;

            var footer = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = 36, ColumnCount = 2 };
            _btnStart = new SimpleButton { Text = "Iniciar migração", Dock = DockStyle.Right, Width = 150 };
            _btnExport = new SimpleButton { Text = "Exportar relatório", Dock = DockStyle.Right, Width = 150, Enabled = false };
            _btnStart.Click += async (s, e) => await RunMigrationAsync();
            _btnExport.Click += BtnExport_Click;

            footer.Controls.Add(_btnExport, 0, 0);
            footer.Controls.Add(_btnStart, 1, 0);

            Controls.Add(_log);
            Controls.Add(footer);
            Controls.Add(progressPanel);
        }

        private async Task RunMigrationAsync()
        {
            if (_running) return;
            _running = true;
            _btnStart.Enabled = false;
            _btnExport.Enabled = false;
            _log.Text = string.Empty;

            AppendLog($"[INFO] Sessão de migração iniciada — destino: {_session.SelectedSubscription?.Name ?? "(nenhuma subscrição)"}");
            if (_session.DryRun) AppendLog("[INFO] Modo de teste (dry-run) activo — nada será escrito no destino");

            foreach (var step in Steps)
            {
                var bar = _bars[step.Key];
                int linesCount = step.LogLines.Length;
                for (int i = 0; i < linesCount; i++)
                {
                    await Task.Delay(400);
                    AppendLog(step.LogLines[i]);
                    bar.Position = (int)((i + 1) / (double)linesCount * 100);
                }
            }

            AppendLog("[OK] Envio para o storage intermédio concluído — aguardando deploy pela infraestrutura Interstellar.");
            _btnExport.Enabled = true;
            _btnStart.Enabled = true;
            _running = false;
        }

        private void AppendLog(string line)
        {
            if (_log.InvokeRequired) { _log.Invoke(new Action(() => AppendLog(line))); return; }
            _log.Text += line + Environment.NewLine;
            _log.SelectionStart = _log.Text.Length;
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
