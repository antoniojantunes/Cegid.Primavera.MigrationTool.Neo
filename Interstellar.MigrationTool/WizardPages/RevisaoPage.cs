using System;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Columns;
using DevExpress.XtraGrid.Views.Grid;
using DevExpress.XtraWizard;
using Interstellar.MigrationTool.Controls;
using Interstellar.MigrationTool.Models;
using Interstellar.MigrationTool.Services;

namespace Interstellar.MigrationTool.WizardPages
{
    /// <summary>Passo "Revisão": resumo do que vai ser migrado, de onde e para onde, antes de executar.</summary>
    public class RevisaoPage : WizardPage
    {
        /// <summary>Uma linha do resumo (um tipo de artefacto).</summary>
        public class SummaryRow
        {
            public string Artefacto { get; set; }
            public int Seleccionados { get; set; }
            public int Total { get; set; }
            public string Detalhe { get; set; }
        }

        private static readonly Color Ok = Color.FromArgb(40, 140, 70);
        private static readonly Color Warn = Color.FromArgb(190, 120, 0);
        private static readonly Color Bad = Color.FromArgb(200, 50, 50);

        private readonly MigrationSession _session;
        private readonly BindingList<SummaryRow> _rows = new BindingList<SummaryRow>();
        private readonly Label _lblOrigem = new Label();
        private readonly Label _lblOrigemDetalhe = new Label();
        private readonly Label _lblDestino = new Label();
        private readonly Label _lblDestinoDetalhe = new Label();
        private readonly Label _lblBanner = new Label();
        private readonly Label _lblOptions = new Label();
        private readonly TextEdit _txtEmail = new TextEdit();
        private readonly ButtonEdit _txtFolder = new ButtonEdit();

        public RevisaoPage(MigrationSession session)
        {
            _session = session;
            Name = "wizardPageRevisao";
            Text = "Revisão";
            DescriptionText = "Confirme os artefactos seleccionados antes de iniciar a migração";
            Padding = new Padding(8, 8, 8, 0);

            // aviso (só visível quando há algo a corrigir)
            _lblBanner.Dock = DockStyle.Top;
            _lblBanner.Height = 30;
            _lblBanner.Visible = false;
            _lblBanner.Padding = new Padding(10, 0, 0, 0);
            _lblBanner.TextAlign = ContentAlignment.MiddleLeft;
            _lblBanner.BackColor = Color.FromArgb(255, 243, 205);
            _lblBanner.ForeColor = Color.FromArgb(110, 80, 20);

            // origem -> destino
            var flow = new TableLayoutPanel
            {
                Dock = DockStyle.Top, Height = 68, ColumnCount = 3, BackColor = Color.White,
                Padding = new Padding(12, 6, 12, 4), Margin = new Padding(0),
            };
            flow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            flow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 60));
            flow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            flow.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); // uma linha com toda a altura do cartão (senão cresce e corta)
            flow.Controls.Add(Block("ORIGEM", _lblOrigem, _lblOrigemDetalhe), 0, 0);
            flow.Controls.Add(new ArrowPanel { Dock = DockStyle.Fill, Margin = new Padding(0) }, 1, 0);
            flow.Controls.Add(Block("DESTINO (CEGID NEO)", _lblDestino, _lblDestinoDetalhe), 2, 0);
            var flowHost = new Panel { Dock = DockStyle.Top, Height = 70, Padding = new Padding(0, 0, 0, 2), BackColor = Color.Silver };
            flowHost.Padding = new Padding(1);
            flowHost.Controls.Add(flow);

            // tabela de artefactos
            var grid = new GridControl { Dock = DockStyle.Fill };
            grid.ForceInitialize();
            var view = (GridView)grid.MainView;
            view.OptionsView.ShowGroupPanel = false;
            view.OptionsView.ShowIndicator = false;
            view.OptionsView.ShowFilterPanelMode = DevExpress.XtraGrid.Views.Base.ShowFilterPanelMode.Never;
            view.OptionsView.EnableAppearanceEvenRow = true;
            view.OptionsBehavior.Editable = false;
            view.OptionsSelection.EnableAppearanceFocusedRow = false;
            view.OptionsSelection.EnableAppearanceFocusedCell = false;
            view.RowHeight = 26;
            grid.DataSource = _rows;

            var colName = view.Columns.AddVisible(nameof(SummaryRow.Artefacto), "Artefacto");
            colName.Width = 200;
            colName.AppearanceCell.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            var colSel = view.Columns.AddVisible(nameof(SummaryRow.Seleccionados), "Seleccionados");
            colSel.Width = 110;
            colSel.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;
            colSel.AppearanceCell.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            colSel.AppearanceHeader.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;
            var colTotal = view.Columns.AddVisible(nameof(SummaryRow.Total), "Disponíveis");
            colTotal.Width = 100;
            colTotal.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;
            colTotal.AppearanceHeader.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;
            view.Columns.AddVisible(nameof(SummaryRow.Detalhe), "Detalhe").Width = 420;
            view.RowCellStyle += (s, e) =>
            {
                if (e.Column.FieldName != nameof(SummaryRow.Seleccionados)) return;
                if (view.GetRow(e.RowHandle) is SummaryRow row)
                    e.Appearance.ForeColor = row.Seleccionados > 0 ? Ok : Color.Gray;
            };

            var grpArtefactos = UiKit.Group("Artefactos a migrar", 0);
            grpArtefactos.Dock = DockStyle.Fill;
            grpArtefactos.Controls.Add(grid);

            // opções
            _lblOptions.Dock = DockStyle.Fill;
            _lblOptions.Padding = new Padding(10, 6, 0, 0);
            var grpOptions = UiKit.Group("Opções de migração", 92);
            grpOptions.Dock = DockStyle.Bottom;
            grpOptions.Controls.Add(_lblOptions);

            var tls = new Label
            {
                Dock = DockStyle.Bottom, Height = 26, ForeColor = Color.Gray, TextAlign = ContentAlignment.MiddleLeft,
                Text = "TLS 1.3 · Dados cifrados em trânsito até ao storage intermédio do Cegid Cloud",
            };

            // email de notificação + pasta de testes
            var grpNotify = BuildNotifyGroup();

            // (os docks Top: o último adicionado fica no topo)
            Controls.Add(grpArtefactos);
            Controls.Add(grpOptions);
            Controls.Add(tls);
            Controls.Add(grpNotify);
            Controls.Add(new Panel { Dock = DockStyle.Top, Height = 8 });
            Controls.Add(flowHost);
            Controls.Add(_lblBanner);
        }

        private GroupControl BuildNotifyGroup()
        {
            _txtEmail.Properties.NullValuePrompt = "nome@empresa.com";
            _txtEmail.EditValueChanged += (s, e) => _session.NotificationEmail = _txtEmail.Text.Trim();

            _txtFolder.Properties.TextEditStyle = DevExpress.XtraEditors.Controls.TextEditStyles.Standard;
            _txtFolder.Text = _session.TargetFolder;
            _txtFolder.EditValueChanged += (s, e) => _session.TargetFolder = _txtFolder.Text.Trim();
            _txtFolder.ButtonClick += (s, e) =>
            {
                using (var dlg = new FolderBrowserDialog { Description = "Pasta de testes para onde segue a migração", SelectedPath = _txtFolder.Text })
                    if (dlg.ShowDialog() == DialogResult.OK) _txtFolder.Text = dlg.SelectedPath;
            };

            var table = new TableLayoutPanel { Dock = DockStyle.Top, Height = 66, ColumnCount = 2, RowCount = 2, Padding = new Padding(6, 6, 6, 0) };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            AddRow(table, 0, "Email para notificação:", _txtEmail);
            AddRow(table, 1, "Pasta de testes (destino):", _txtFolder);

            var note = new Label
            {
                Dock = DockStyle.Fill, ForeColor = Color.Gray, Padding = new Padding(8, 2, 8, 0),
                Text = "Receberá um email quando a infraestrutura Cegid Neo concluir a passagem para a subscrição (pode demorar horas); " +
                       "não precisa de manter a ferramenta aberta. Por agora é uma simulação: tudo segue para a pasta de testes.",
            };

            var group = UiKit.Group("Notificação e destino dos ficheiros", 132);
            group.Controls.Add(note);
            group.Controls.Add(table);
            return group;
        }

        private static void AddRow(TableLayoutPanel table, int row, string label, Control editor)
        {
            table.Controls.Add(new LabelControl { Text = label, Anchor = AnchorStyles.Left, Appearance = { ForeColor = UiKit.LabelGray } }, 0, row);
            editor.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            editor.Margin = new Padding(0, 3, 0, 3);
            table.Controls.Add(editor, 1, row);
        }

        /// <summary>Valida o email e a pasta antes de avançar para a execução.</summary>
        public bool ValidateForExecution(out string message)
        {
            var email = (_txtEmail.Text ?? string.Empty).Trim();
            if (!IsValidEmail(email))
            {
                message = "Indique um email válido para ser notificado quando a infraestrutura Cegid Neo concluir a passagem para a subscrição.";
                _txtEmail.Focus();
                return false;
            }
            var folder = (_txtFolder.Text ?? string.Empty).Trim();
            if (folder.Length == 0 || folder.IndexOfAny(System.IO.Path.GetInvalidPathChars()) >= 0 || !System.IO.Path.IsPathRooted(folder))
            {
                message = "Indique uma pasta de testes válida (caminho completo).";
                _txtFolder.Focus();
                return false;
            }
            message = null;
            return true;
        }

        private static bool IsValidEmail(string email)
        {
            if (string.IsNullOrWhiteSpace(email)) return false;
            try
            {
                var addr = new System.Net.Mail.MailAddress(email);
                return addr.Address == email && email.Substring(email.IndexOf('@')).Contains(".");
            }
            catch (FormatException) { return false; }
        }

        /// <summary>Seta origem → destino desenhada (não é texto), centrada na célula em largura e altura.</summary>
        private class ArrowPanel : Panel
        {
            public ArrowPanel()
            {
                DoubleBuffered = true;
                BackColor = Color.White;
            }

            protected override void OnResize(EventArgs e)
            {
                base.OnResize(e);
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                float cy = ClientSize.Height / 2f;
                float length = Math.Min(34f, ClientSize.Width - 12f);
                float x1 = (ClientSize.Width - length) / 2f, x2 = x1 + length;
                using (var pen = new Pen(UiKit.Blue, 2f) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round })
                {
                    e.Graphics.DrawLine(pen, x1, cy, x2, cy);
                    e.Graphics.DrawLine(pen, x2 - 7f, cy - 6f, x2, cy);
                    e.Graphics.DrawLine(pen, x2 - 7f, cy + 6f, x2, cy);
                }
            }
        }

        private static Control Block(string caption, Label value, Label detail)
        {
            var panel = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
            detail.Dock = DockStyle.Fill;
            detail.ForeColor = Color.Gray;
            value.Dock = DockStyle.Top;
            value.Height = 24;
            value.Font = new Font("Segoe UI", 12F, FontStyle.Bold);
            var cap = new Label { Text = caption, Dock = DockStyle.Top, Height = 16, ForeColor = Color.Gray, Font = new Font("Segoe UI", 7.5F, FontStyle.Bold) };
            panel.Controls.Add(detail);
            panel.Controls.Add(value);
            panel.Controls.Add(cap);
            return panel;
        }

        /// <summary>Chamar antes de mostrar a página, para actualizar os valores.</summary>
        public void RefreshSummary()
        {
            // sugere o email do Cegid Account autenticado, se ainda não houver um
            if (string.IsNullOrWhiteSpace(_txtEmail.Text) && !string.IsNullOrWhiteSpace(_session.CegidToken?.Email))
                _txtEmail.Text = _session.CegidToken.Email;

            var data = _session.Data;
            var users = data.Users.Where(u => u.IsSelected).ToList();
            int semCegid = users.Count(u => !u.HasCegidId);
            var anexosActivos = data.Attachments.Where(a => a.IsEnabled).ToList();
            int anexos = data.Attachments.Sum(a => a.EffectiveSelectedCount);
            int tabelas = data.Attachments.Count(a => a.EffectiveSelectedCount > 0);
            long bytes = data.Attachments.Sum(a => a.EffectiveSelectedBytes);
            long bytesTotal = anexosActivos.Sum(a => a.TotalBytes);
            int reportesDisp = data.Reports.Count(r => r.IsEnabled);

            _rows.RaiseListChangedEvents = false;
            _rows.Clear();
            _rows.Add(new SummaryRow { Artefacto = "Empresas (BDs)", Seleccionados = data.Companies.Count(c => c.IsSelected), Total = data.Companies.Count,
                Detalhe = "Esquema e dados das empresas escolhidas" });
            int objectos = data.Companies.Any(c => c.IsSelected) ? _session.Conformity.ToRemoveCount : 0;
            int objectosTotal = _session.Conformity.All.Count();
            _rows.Add(new SummaryRow { Artefacto = "Conformidade das BDs", Seleccionados = objectos, Total = objectosTotal,
                Detalhe = !_session.Conformity.IsAnalysed ? "Análise por fazer"
                    : objectos == 0 ? "Nenhum objecto de uso local a remover"
                    : $"{objectos} objectos removidos de cópias de trabalho de {_session.Conformity.CompaniesWithRemovals} empresa(s)" });
            _rows.Add(new SummaryRow { Artefacto = "Dados da instalação", Seleccionados = data.InstallationItems.Count(i => i.IsSelected), Total = data.InstallationItems.Count,
                Detalhe = "Perfis, acessos e aplicações da instalação (JSON)" });
            _rows.Add(new SummaryRow { Artefacto = "Utilizadores", Seleccionados = users.Count, Total = data.Users.Count,
                Detalhe = semCegid > 0 ? $"{semCegid} sem Cegid ID serão ignorados" : "Todos com Cegid ID" });
            _rows.Add(new SummaryRow { Artefacto = "Reportes customizados", Seleccionados = data.Reports.Count(r => r.IsSelected), Total = reportesDisp,
                Detalhe = "Só os das empresas escolhidas" });
            _rows.Add(new SummaryRow { Artefacto = "Anexos", Seleccionados = anexos, Total = anexosActivos.Sum(a => a.EligibleCount),
                Detalhe = anexos == 0 ? "Nenhum anexo seleccionado"
                    : $"{tabelas} {(tabelas == 1 ? "tabela" : "tabelas")} · espaço {SizeFormat.Format(bytes)} de {SizeFormat.Format(bytesTotal)}" });
            _rows.RaiseListChangedEvents = true;
            _rows.ResetBindings();

            // origem / destino
            _lblOrigem.Text = _session.LocalUsername ?? "—";
            _lblOrigemDetalhe.Text = $"Instância {_session.Instance} · {_session.DetectedVersion}";
            var sub = _session.SelectedSubscription;
            _lblDestino.Text = sub?.Name ?? "Nenhuma subscrição seleccionada";
            _lblDestino.ForeColor = sub == null ? Bad : Color.Black;
            _lblDestinoDetalhe.Text = sub != null ? $"Subscrição {sub.Id}" : "Volte ao passo anterior e escolha a subscrição destino";
            _lblOrigem.ForeColor = Color.Black;

            // avisos
            bool nada = _rows.All(r => r.Seleccionados == 0);
            if (sub == null) ShowBanner("⚠  Escolha a subscrição destino (passo \"Subscrição destino\") antes de iniciar a migração.", Bad);
            else if (nada) ShowBanner("⚠  Não há nenhum artefacto seleccionado.", Warn);
            else _lblBanner.Visible = false;

            _lblOptions.Text =
                Tick(_session.VerifyIntegrity, "Verificar integridade dos dados antes de migrar") + Environment.NewLine +
                Tick(_session.AutoBackup, "Criar backup automático na origem antes de iniciar") + Environment.NewLine +
                Tick(_session.DryRun, "Modo de teste (dry-run): simula sem escrever no destino") + Environment.NewLine +
                Tick(_session.IgnoreNonCriticalErrors, "Ignorar erros não críticos e continuar");
        }

        private void ShowBanner(string text, Color color)
        {
            _lblBanner.Text = text;
            _lblBanner.ForeColor = color == Bad ? Color.FromArgb(150, 30, 30) : Color.FromArgb(110, 80, 20);
            _lblBanner.BackColor = color == Bad ? Color.FromArgb(253, 232, 232) : Color.FromArgb(255, 243, 205);
            _lblBanner.Visible = true;
        }

        private static string Tick(bool on, string text) => (on ? "☑  " : "☐  ") + text;
    }
}
