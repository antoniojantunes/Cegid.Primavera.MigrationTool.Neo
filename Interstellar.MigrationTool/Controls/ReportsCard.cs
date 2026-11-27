using System;
using System.ComponentModel;
using System.Linq;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Repository;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Columns;
using DevExpress.XtraGrid.Views.Grid;
using Interstellar.MigrationTool.Models;
using Interstellar.MigrationTool.Services;

namespace Interstellar.MigrationTool.Controls
{
    /// <summary>
    /// "Reportes customizados" card: grid of .rpt files with a free-text filter
    /// (via DevExpress SearchControl) and an "Empresa" combo filter, equivalent
    /// to filterReportes() in the HTML prototype. Disabled rows (company not
    /// selected) are greyed out and cannot be checked.
    /// </summary>
    public class ReportsCard : ArtifactCardBase
    {
        private readonly GridControl _grid = new GridControl { Dock = DockStyle.Fill };
        private readonly GridView _view;
        private readonly SearchControl _search;
        private readonly ComboBoxEdit _cmbEmpresa;
        private BindingList<ReportItem> _source;

        public ReportsCard() : base("📄", "Reportes customizados")
        {
            _grid.ForceInitialize();
            _view = _grid.MainView as GridView;
            _view.OptionsView.ShowGroupPanel = false;
            _view.OptionsBehavior.Editable = true;
            BuildColumns();

            var toolbar = new TableLayoutPanel { Dock = DockStyle.Top, Height = 64, ColumnCount = 3, RowCount = 2 };
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));

            var btnAll = new SimpleButton { Text = "Todos", Width = 70, Dock = DockStyle.Right };
            var btnNone = new SimpleButton { Text = "Nenhum", Width = 70, Dock = DockStyle.Right };
            btnAll.Click += (s, e) => SetAll(true);
            btnNone.Click += (s, e) => SetAll(false);

            _search = new SearchControl { Dock = DockStyle.Fill, Client = _grid, Properties = { NullValuePrompt = "Filtrar reportes…" } };

            _cmbEmpresa = new ComboBoxEdit { Dock = DockStyle.Fill };
            _cmbEmpresa.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
            _cmbEmpresa.Properties.Items.Add("Todas as empresas");
            _cmbEmpresa.SelectedIndex = 0;
            _cmbEmpresa.SelectedIndexChanged += (s, e) => ApplyFilter();

            var lblEmpresa = new LabelControl { Text = "Empresa", Dock = DockStyle.Top, Appearance = { ForeColor = System.Drawing.Color.Gray, Font = new System.Drawing.Font("Segoe UI", 7.5F) } };
            var empresaWrap = new Panel { Dock = DockStyle.Fill };
            empresaWrap.Controls.Add(_cmbEmpresa);
            empresaWrap.Controls.Add(lblEmpresa);

            toolbar.Controls.Add(_search, 0, 0);
            toolbar.SetRowSpan(_search, 2);
            toolbar.Controls.Add(empresaWrap, 1, 0);
            toolbar.SetRowSpan(empresaWrap, 2);

            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
            actions.Controls.Add(btnNone);
            actions.Controls.Add(btnAll);
            toolbar.Controls.Add(actions, 2, 0);

            ContentPanel.Controls.Add(_grid);
            ContentPanel.Controls.Add(toolbar);

            MasterToggled += (s, on) => SetAll(on);
        }

        /// <summary>Repõe as empresas disponíveis no filtro "Empresa" (após carregar da instalação).</summary>
        public void SetCompanyCodes(System.Collections.Generic.IEnumerable<string> codes)
        {
            _cmbEmpresa.Properties.Items.Clear();
            _cmbEmpresa.Properties.Items.Add("Todas as empresas");
            foreach (var code in codes) _cmbEmpresa.Properties.Items.Add(code);
            _cmbEmpresa.SelectedIndex = 0;
        }
        private void BuildColumns()
        {
            GridColumn AddCol(string field, string caption, int width)
            {
                var c = _view.Columns.AddVisible(field, caption);
                c.Width = width;
                c.OptionsColumn.AllowEdit = field == nameof(ReportItem.IsSelected);
                return c;
            }

            var colSel = AddCol(nameof(ReportItem.IsSelected), string.Empty, 30);
            colSel.ColumnEdit = new RepositoryItemCheckEdit();

            AddCol(nameof(ReportItem.FileName), "Ficheiro", 220);
            AddCol(nameof(ReportItem.EmpresaCode), "Empresa", 110);
            AddCol(nameof(ReportItem.Option), "Opção associada", 180);
            AddCol(nameof(ReportItem.AvailabilityLabel), "Disponibilidade", 150);

            _view.RowCellStyle += (s, e) =>
            {
                if (e.Column.FieldName == nameof(ReportItem.IsSelected)) return;
                var row = _view.GetRow(e.RowHandle) as ReportItem;
                if (row != null && !row.IsEnabled)
                {
                    e.Appearance.ForeColor = System.Drawing.Color.Gray;
                    e.Appearance.BackColor = System.Drawing.Color.FromArgb(246, 246, 246);
                }
            };
            _view.ShowingEditor += (s, e) =>
            {
                var row = _view.GetFocusedRow() as ReportItem;
                if (row != null && !row.IsEnabled) e.Cancel = true;
            };
        }

        public void Bind(BindingList<ReportItem> source)
        {
            _source = source;
            _grid.DataSource = source;
            source.ListChanged += (s, e) => RefreshMeta();
            RefreshMeta();
        }

        private void ApplyFilter()
        {
            if (_cmbEmpresa.SelectedIndex <= 0) { _view.ActiveFilterString = string.Empty; return; }
            string code = _cmbEmpresa.Text;
            _view.ActiveFilterString = $"[{nameof(ReportItem.EmpresaCode)}] = '{code}'";
        }

        private void SetAll(bool value)
        {
            foreach (var item in _source.Where(i => i.IsEnabled)) item.IsSelected = value;
        }

        private void RefreshMeta()
        {
            int total = _source.Count;
            int sel = _source.Count(i => i.IsSelected);
            SetMeta($"{sel} de {total} seleccionados");
            SetMasterState(sel, total);
        }
    }
}
