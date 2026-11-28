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
            _view.OptionsView.ShowFilterPanelMode = DevExpress.XtraGrid.Views.Base.ShowFilterPanelMode.Never;
            _view.OptionsBehavior.Editable = true;
            BuildColumns();

            // uma só linha: pesquisa | empresa | botões — todos com o rótulo por cima, para ficarem alinhados
            var toolbar = new TableLayoutPanel { Dock = DockStyle.Top, Height = 52, ColumnCount = 3, RowCount = 1 };
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));

            var btnAll = new SimpleButton { Text = "Todos", Width = 76, Height = 24, Margin = new Padding(0, 0, 6, 0) };
            var btnNone = new SimpleButton { Text = "Nenhum", Width = 76, Height = 24, Margin = new Padding(0) };
            btnAll.Click += (s, e) => SetAll(true);
            btnNone.Click += (s, e) => SetAll(false);

            _search = new SearchControl { Dock = DockStyle.Fill, Client = _grid, Properties = { NullValuePrompt = "Filtrar reportes…" } };

            _cmbEmpresa = new ComboBoxEdit { Dock = DockStyle.Fill };
            _cmbEmpresa.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
            _cmbEmpresa.Properties.Items.Add("Todas as empresas");
            _cmbEmpresa.SelectedIndex = 0;
            _cmbEmpresa.SelectedIndexChanged += (s, e) => ApplyFilter();

            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, Padding = new Padding(0, 18, 0, 0), WrapContents = false };
            actions.Controls.Add(btnAll);
            actions.Controls.Add(btnNone);

            toolbar.Controls.Add(Labeled("Pesquisar", _search), 0, 0);
            toolbar.Controls.Add(Labeled("Empresa", _cmbEmpresa), 1, 0);
            toolbar.Controls.Add(actions, 2, 0);
            ContentPanel.Controls.Add(_grid);
            ContentPanel.Controls.Add(toolbar);

            MasterToggled += (s, on) => SetAll(on);
        }

        private static Panel Labeled(string label, Control editor)
        {
            var lbl = new LabelControl { Text = label, Dock = DockStyle.Top, Appearance = { ForeColor = System.Drawing.Color.Gray, Font = new System.Drawing.Font("Segoe UI", 7.5F) } };
            var wrapper = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 0, 8, 0) };
            wrapper.Controls.Add(editor);
            wrapper.Controls.Add(lbl);
            return wrapper;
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

            var colSel = AddCol(nameof(ReportItem.IsSelected), " ", 30);
            colSel.ColumnEdit = new RepositoryItemCheckEdit();

            AddCol(nameof(ReportItem.FileName), "Ficheiro", 220);
            AddCol(nameof(ReportItem.EmpresaCode), "Empresa", 110);
            AddCol(nameof(ReportItem.Option), "Opção associada", 180);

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
            ApplyFilter();
            RefreshMeta();
        }

        private void ApplyFilter()
        {
            // só aparecem os reportes das empresas escolhidas (IsEnabled = empresa seleccionada)
            string filter = $"[{nameof(ReportItem.IsEnabled)}] = True";
            if (_cmbEmpresa.SelectedIndex > 0)
                filter += $" and [{nameof(ReportItem.EmpresaCode)}] = '{_cmbEmpresa.Text}'";
            _view.ActiveFilterString = filter;
        }

        private void SetAll(bool value)
        {
            foreach (var item in _source.Where(i => i.IsEnabled)) item.IsSelected = value;
        }

        private void RefreshMeta()
        {
            var visible = _source.Where(i => i.IsEnabled).ToList();
            int total = visible.Count;
            int sel = visible.Count(i => i.IsSelected);
            SetMeta($"{sel} de {total} seleccionados");
            SetMasterState(sel, total);
        }
    }
}
