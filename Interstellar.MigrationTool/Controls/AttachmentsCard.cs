using System;
using System.ComponentModel;
using System.Linq;
using System.Windows.Forms;
using DevExpress.Utils;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraEditors.Repository;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Columns;
using DevExpress.XtraGrid.Views.Grid;
using Interstellar.MigrationTool.Forms;
using Interstellar.MigrationTool.Models;

namespace Interstellar.MigrationTool.Controls
{
    /// <summary>
    /// Cartão "Anexos": uma linha por tabela e empresa, com o filtro "Empresa" e o filtro "A partir de"
    /// (só interessam os anexos com data igual ou posterior). Duplo clique numa linha abre a janela com o
    /// detalhe de todos os anexos dessa linha, onde se marca/desmarca ficheiro a ficheiro.
    /// </summary>
    public class AttachmentsCard : ArtifactCardBase
    {
        private readonly GridControl _grid = new GridControl { Dock = DockStyle.Fill };
        private readonly GridView _view;
        private readonly ComboBoxEdit _cmbEmpresa;
        private readonly DateEdit _dateSince;
        private BindingList<AttachmentFolderItem> _source;
        private readonly Label _lblFolder;

        public AttachmentsCard() : base("📎", "Anexos")
        {
            _grid.ForceInitialize();
            _view = _grid.MainView as GridView;
            _view.OptionsView.ShowGroupPanel = false;
            _view.OptionsView.ShowFilterPanelMode = DevExpress.XtraGrid.Views.Base.ShowFilterPanelMode.Never;
            _view.OptionsBehavior.Editable = true;
            _view.OptionsDetail.EnableMasterViewMode = false; // o detalhe abre-se por duplo clique, não em master-detail
            BuildColumns();

            var toolbar = new TableLayoutPanel { Dock = DockStyle.Top, Height = 56, ColumnCount = 3, RowCount = 1 };
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));

            _cmbEmpresa = MakeFilterCombo("Empresa", out var wrapEmpresa);
            _cmbEmpresa.Properties.Items.Add("Todas as empresas");
            _cmbEmpresa.SelectedIndex = 0;
            _cmbEmpresa.SelectedIndexChanged += (s, e) => ApplyFilter();

            _dateSince = new DateEdit { Dock = DockStyle.Fill };
            _dateSince.Properties.NullText = "Todas as datas";
            _dateSince.Properties.AllowNullInput = DefaultBoolean.True;
            _dateSince.Properties.ShowClear = true;
            _dateSince.Properties.DisplayFormat.FormatType = FormatType.DateTime;
            _dateSince.Properties.DisplayFormat.FormatString = "dd/MM/yyyy";
            _dateSince.Properties.EditFormat.FormatType = FormatType.DateTime;
            _dateSince.Properties.EditFormat.FormatString = "dd/MM/yyyy";
            _dateSince.EditValue = null;
            _dateSince.EditValueChanged += (s, e) => ApplySince();
            var wrapSince = Wrap("Anexos a partir de", _dateSince);

            var hint = new Label
            {
                Text = "Duplo clique numa linha para ver e escolher os anexos em detalhe.",
                Dock = DockStyle.Fill,
                ForeColor = System.Drawing.Color.Gray,
                TextAlign = System.Drawing.ContentAlignment.BottomLeft,
            };

            toolbar.Controls.Add(wrapEmpresa, 0, 0);
            toolbar.Controls.Add(wrapSince, 1, 0);
            hint.Dock = DockStyle.Bottom;
            hint.Height = 22;
            hint.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            _lblFolder = new Label { Dock = DockStyle.Bottom, Height = 22, ForeColor = System.Drawing.Color.Gray, TextAlign = System.Drawing.ContentAlignment.MiddleLeft, Text = "Pasta dos anexos: —" };

            var btnAll = new SimpleButton { Text = "Todos", Width = 70, Dock = DockStyle.Right };
            var btnNone = new SimpleButton { Text = "Nenhum", Width = 70, Dock = DockStyle.Right };
            btnAll.Click += (s, e) => SetAll(true);
            btnNone.Click += (s, e) => SetAll(false);
            var actions = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 28, FlowDirection = FlowDirection.RightToLeft };
            actions.Controls.Add(btnNone);
            actions.Controls.Add(btnAll);

            ContentPanel.Controls.Add(_grid);
            ContentPanel.Controls.Add(toolbar);
            ContentPanel.Controls.Add(actions);
            ContentPanel.Controls.Add(hint);
            ContentPanel.Controls.Add(_lblFolder);

            _view.DoubleClick += View_DoubleClick;
            _view.CellValueChanged += View_CellValueChanged;
            MasterToggled += (s, on) => SetAll(on);
        }

        private static ComboBoxEdit MakeFilterCombo(string label, out Panel wrapper)
        {
            var combo = new ComboBoxEdit { Dock = DockStyle.Fill };
            combo.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
            wrapper = Wrap(label, combo);
            return combo;
        }

        private static Panel Wrap(string label, Control editor)
        {
            var lbl = new LabelControl { Text = label, Dock = DockStyle.Top, Appearance = { ForeColor = System.Drawing.Color.Gray, Font = new System.Drawing.Font("Segoe UI", 7.5F) } };
            var wrapper = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 0, 8, 0) };
            wrapper.Controls.Add(editor);
            wrapper.Controls.Add(lbl);
            return wrapper;
        }

        /// <summary>Mostra a pasta onde estão os ficheiros dos anexos (obtida da instalação).</summary>
        public void SetAttachmentsFolder(string folder, int withoutFile = 0)
        {
            _lblFolder.Text = string.IsNullOrEmpty(folder)
                ? "Pasta dos anexos: não encontrada — o espaço ocupado não pôde ser calculado"
                : $"Pasta dos anexos: {folder}" +
                  (withoutFile > 0 ? $"  ·  {withoutFile} anexos sem ficheiro nesta pasta foram ignorados" : string.Empty);
        }

        /// <summary>Repõe as empresas do filtro "Empresa" e limpa a data (após carregar da instalação).</summary>
        public void SetCompanyCodes(System.Collections.Generic.IEnumerable<string> codes)
        {
            _cmbEmpresa.Properties.Items.Clear();
            _cmbEmpresa.Properties.Items.Add("Todas as empresas");
            foreach (var code in codes) _cmbEmpresa.Properties.Items.Add(code);
            _cmbEmpresa.SelectedIndex = 0;
            _dateSince.EditValue = null;
        }

        private void BuildColumns()
        {
            GridColumn AddCol(string field, string caption, int width)
            {
                var c = _view.Columns.AddVisible(field, caption);
                c.Width = width;
                c.OptionsColumn.AllowEdit = field == nameof(AttachmentFolderItem.IsSelected);
                return c;
            }

            var colSel = AddCol(nameof(AttachmentFolderItem.IsSelected), " ", 30);
            colSel.ColumnEdit = new RepositoryItemCheckEdit();

            AddCol(nameof(AttachmentFolderItem.FolderName), "Tabela", 260);
            AddCol(nameof(AttachmentFolderItem.EmpresaCode), "Empresa", 110);
            AddCol(nameof(AttachmentFolderItem.CountLabel), "Anexos seleccionados", 130);
            AddCol(nameof(AttachmentFolderItem.SizeSummary), "Espaço (seleccionado de total)", 190);
            var colDate = AddCol(nameof(AttachmentFolderItem.LastModified), "Último anexo", 120);
            colDate.DisplayFormat.FormatType = FormatType.DateTime;
            colDate.DisplayFormat.FormatString = "dd/MM/yyyy";

            _view.ShowingEditor += (s, e) =>
            {
                var row = _view.GetFocusedRow() as AttachmentFolderItem;
                if (row != null && !row.IsEnabled) e.Cancel = true;
            };
        }

        public void Bind(BindingList<AttachmentFolderItem> source)
        {
            _source = source;
            _grid.DataSource = source;
            source.ListChanged += (s, e) => RefreshMeta();
            ApplyFilter();
            RefreshMeta();
        }

        // ---- filtros -------------------------------------------------------------------------

        private void ApplyFilter()
        {
            // só as empresas escolhidas (IsEnabled) e só linhas com anexos a partir da data indicada
            var conditions = new System.Collections.Generic.List<string>
            {
                $"[{nameof(AttachmentFolderItem.IsEnabled)}] = True",
                $"[{nameof(AttachmentFolderItem.EligibleCount)}] > 0",
            };
            if (_cmbEmpresa.SelectedIndex > 0)
                conditions.Add($"[{nameof(AttachmentFolderItem.EmpresaCode)}] = '{_cmbEmpresa.Text}'");
            _view.ActiveFilterString = string.Join(" and ", conditions);
        }

        private void ApplySince()
        {
            if (_source == null) return;
            DateTime? since = _dateSince.EditValue is DateTime d ? d.Date : (DateTime?)null;
            foreach (var item in _source.ToList()) item.ApplySince(since);
            ApplyFilter();
            RefreshMeta();
        }

        // ---- interacção ----------------------------------------------------------------------

        private void View_CellValueChanged(object sender, DevExpress.XtraGrid.Views.Base.CellValueChangedEventArgs e)
        {
            // clique no checkbox da linha: selecciona/desselecciona todos os anexos elegíveis
            if (e.Column.FieldName != nameof(AttachmentFolderItem.IsSelected)) return;
            if (_view.GetRow(e.RowHandle) is AttachmentFolderItem item)
                item.ApplyRowSelection(item.IsSelected);
        }

        private void View_DoubleClick(object sender, EventArgs e)
        {
            var point = _grid.PointToClient(Cursor.Position);
            var hit = _view.CalcHitInfo(point);
            if (!hit.InRow || hit.RowHandle < 0) return;
            if (hit.Column != null && hit.Column.FieldName == nameof(AttachmentFolderItem.IsSelected)) return;

            if (_view.GetRow(hit.RowHandle) is AttachmentFolderItem item && item.IsEnabled)
                OpenDetail(item);
        }

        private void OpenDetail(AttachmentFolderItem item)
        {
            using (var form = new AttachmentDetailForm(item))
                form.ShowDialog(FindForm());
            _view.RefreshData();
            RefreshMeta();
        }

        private void SetAll(bool value)
        {
            foreach (var item in _source.Where(i => i.IsEnabled && i.EligibleCount > 0).ToList())
                item.ApplyRowSelection(value);
        }

        private void RefreshMeta()
        {
            if (_source == null) return;
            var visible = _source.Where(i => i.IsEnabled).ToList();
            int total = visible.Sum(i => i.EligibleCount);
            int sel = visible.Sum(i => i.EffectiveSelectedCount);
            long totalBytes = visible.Sum(i => i.TotalBytes);
            long selBytes = visible.Sum(i => i.EffectiveSelectedBytes);
            SetMeta($"{sel} de {total} anexos seleccionados · espaço: {SizeFormat.Format(selBytes)} de {SizeFormat.Format(totalBytes)}");
            SetMasterState(sel, total);
        }
    }
}
