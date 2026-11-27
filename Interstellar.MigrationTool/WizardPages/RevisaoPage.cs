using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.XtraWizard;
using Interstellar.MigrationTool.Services;

namespace Interstellar.MigrationTool.WizardPages
{
    /// <summary>Step 4 — Review summary before executing the migration.</summary>
    public class RevisaoPage : WizardPage
    {
        private readonly MigrationSession _session;
        private readonly TableLayoutPanel _metricsTable;
        private readonly LabelControl _lblFlow;

        public RevisaoPage(MigrationSession session)
        {
            _session = session;
            Name = "wizardPageRevisao";
            Text = "Revisão";
            DescriptionText = "Confirme os artefactos seleccionados antes de iniciar a migração";

            _metricsTable = new TableLayoutPanel { Dock = DockStyle.Top, Height = 110, ColumnCount = 5 };
            for (int i = 0; i < 5; i++) _metricsTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20));

            _lblFlow = new LabelControl
            {
                Dock = DockStyle.Top,
                Height = 50,
                Appearance = { Font = new Font("Segoe UI", 10F, FontStyle.Bold) },
                Text = string.Empty
            };

            var tlsNotice = new LabelControl
            {
                Dock = DockStyle.Bottom,
                Text = "🔒  TLS 1.3 · Dados cifrados em trânsito até ao storage intermédio do Cegid Cloud",
                Appearance = { ForeColor = Color.Gray },
                Padding = new Padding(4)
            };

            Controls.Add(tlsNotice);
            Controls.Add(_metricsTable);
            Controls.Add(_lblFlow);
        }

        /// <summary>Call before navigating to this page to compute the latest counters.</summary>
        public void RefreshSummary()
        {
            int empresas = _session.Data.Companies.Count(c => c.IsSelected);
            int instalacao = _session.Data.InstallationItems.Count(i => i.IsSelected);
            int utilizadores = _session.Data.Users.Count(u => u.IsSelected);
            int reportes = _session.Data.Reports.Count(r => r.IsSelected);
            int anexos = _session.Data.Attachments.Count(a => a.IsSelected);
            double totalSizeGb = _session.Data.Attachments.Where(a => a.IsSelected).Sum(a => a.SizeGB);

            _metricsTable.Controls.Clear();
            AddMetric(0, "Empresas", empresas.ToString());
            AddMetric(1, "Componentes", instalacao.ToString());
            AddMetric(2, "Utilizadores", utilizadores.ToString());
            AddMetric(3, "Reportes", reportes.ToString());
            AddMetric(4, "Anexos", $"{anexos} ({totalSizeGb:0.0} GB)");

            string origem = $"{_session.Instance} ({_session.LocalUsername ?? "—"})";
            string destino = _session.SelectedSubscription?.Name ?? "— nenhuma subscrição seleccionada —";
            _lblFlow.Text = $"{origem}   →   Interstellar: {destino}";
        }

        private void AddMetric(int col, string label, string value)
        {
            var panel = new PanelControl { Dock = DockStyle.Fill };
            var lblValue = new LabelControl { Text = value, Dock = DockStyle.Top, Appearance = { Font = new Font("Segoe UI", 14F, FontStyle.Bold) } };
            var lblLabel = new LabelControl { Text = label, Dock = DockStyle.Top, Appearance = { ForeColor = Color.Gray } };
            panel.Controls.Add(lblLabel);
            panel.Controls.Add(lblValue);
            _metricsTable.Controls.Add(panel, col, 0);
        }
    }
}
