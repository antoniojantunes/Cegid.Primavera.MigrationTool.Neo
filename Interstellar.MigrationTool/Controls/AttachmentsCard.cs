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
    /// "Anexos" card: grid of attachment folders with three combo filters —
    /// Empresa, Tamanho and Última alteração — equivalent to filterAnexos()
    /// in the HTML prototype. Uses GridView.ActiveFilterString so all three
    /// conditions combine naturally.
    /// </summary>
    public class AttachmentsCard : ArtifactCardBase
    {
        private readonly GridControl _grid = new GridControl { Dock = DockStyle.Fill };
        private readonly GridView _view;
        private readonly ComboBoxEdit _cmbEmpresa;
        private readonly ComboBoxEdit _cmbTamanho;
        private readonly ComboBoxEdit _cmbData;
        private BindingList<AttachmentFolderItem> _source;

        // Reference "now" for the date filters — mirrors ANEXOS_NOW in the HTML prototype.
        private static readonly DateTime Now = DateTime.Today;

        public AttachmentsCard() : base("📎", "Anexos")
        {
            _grid.ForceInitialize();
            _view = _grid.MainView as GridView;
            _view.OptionsView.ShowGroupPanel = false;
            _view.OptionsBehavior.Editable = true;
            BuildColumns();

            var toolbar = new TableLayoutPanel { Dock = DockStyle.Top, Height = 64, ColumnCount = 4, RowCount = 2 };
            for (int i = 0; i < 3; i++) toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));

            _cmbEmpresa = MakeFilterCombo("Empresa", out var wrapEmpresa);
            _cmbEmpresa.Properties.Items.Add("Todas as empresas");
            _cmbEmpresa.SelectedIndex = 0;
            _cmbEmpresa.SelectedIndexChanged += (s, e) => ApplyFilter();

            _cmbTamanho = MakeFilterCombo("Tamanho", out var wrapTamanho);
            _cmbTamanho.Properties.Items.AddRange(new object[]
            {
                "Todos os tamanhos", "Menor que 500 MB", "500 MB – 1 GB", "Maior que 1 GB"
            });
            _cmbTamanho.SelectedIndex = 0;
            _cmbTamanho.SelectedIndexChanged += (s, e) => ApplyFilter();

            _cmbData = MakeFilterCombo("Última alteração", out var wrapData);
            _cmbData.Properties.Items.AddRange(new object[]
            {
                "Todas as datas", "Últimos 30 dias", "Últimos 90 dias", "Há mais de 90 dias"
            });
            _cmbData.SelectedIndex = 0;
            _cmbData.SelectedIndexChanged += (s, e) => ApplyFilter();

            var btnClear = new SimpleButton { Text = "Limpar filtros", Dock = DockStyle.Bottom, Height = 24 };
            btnClear.Click += (s, e) =>
            {
                _cmbEmpresa.SelectedIndex = 0;
                _cmbTamanho.SelectedIndex = 0;
                _cmbData.SelectedIndex = 0;
                ApplyFilter();
            };
            var wrapClear = new Panel { Dock = DockStyle.Fill };
            wrapClear.Controls.Add(btnClear);

            var btnAll = new SimpleButton { Text = "Todas", Width = 70, Dock = DockStyle.Right };
            var btnNone = new SimpleButton { Text = "Nenhuma", Width = 70, Dock = DockStyle.Right };
            btnAll.Click += (s, e) => SetAll(true);
            btnNone.Click += (s, e) => SetAll(false);
            var actions = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 28, FlowDirection = FlowDirection.RightToLeft };
            actions.Controls.Add(btnNone);
            actions.Controls.Add(btnAll);

            toolbar.Controls.Add(wrapEmpresa, 0, 0);
            toolbar.Controls.Add(wrapTamanho, 1, 0);
            toolbar.Controls.Add(wrapData, 2, 0);
            toolbar.Controls.Add(wrapClear, 3, 0);
            toolbar.SetRowSpan(wrapEmpresa, 2);
            toolbar.SetRowSpan(wrapTamanho, 2);
            toolbar.SetRowSpan(wrapData, 2);

            ContentPanel.Controls.Add(_grid);
            ContentPanel.Controls.Add(toolbar);
            ContentPanel.Controls.Add(actions);

            MasterToggled += (s, on) => SetAll(on);
        }

        private static ComboBoxEdit MakeFilterCombo(string label, out Panel wrapper)
        {
            var combo = new ComboBoxEdit { Dock = DockStyle.Fill };
            combo.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
            var lbl = new LabelControl { Text = label, Dock = DockStyle.Top, Appearance = { ForeColor = System.Drawing.Color.Gray, Font = new System.Drawing.Font("Segoe UI", 7.5F) } };
            wrapper = new Panel { Dock = DockStyle.Fill };
            wrapper.Controls.Add(combo);
            wrapper.Controls.Add(lbl);
            return combo;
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
                c.OptionsColumn.AllowEdit = field == nameof(AttachmentFolderItem.IsSelected);
                return c;
            }

            var colSel = AddCol(nameof(AttachmentFolderItem.IsSelected), string.Empty, 30);
            colSel.ColumnEdit = new RepositoryItemCheckEdit();

            AddCol(nameof(AttachmentFolderItem.SummaryLabel), "Pasta", 280);
            AddCol(nameof(AttachmentFolderItem.EmpresaCode), "Empresa", 110);
            var colDate = AddCol(nameof(AttachmentFolderItem.LastModified), "Última alteração", 130);
            colDate.DisplayFormat.FormatType = DevExpress.Utils.FormatType.DateTime;
            colDate.DisplayFormat.FormatString = "dd/MM/yyyy";
            AddCol(nameof(AttachmentFolderItem.AvailabilityLabel), "Disponibilidade", 150);

            _view.RowCellStyle += (s, e) =>
            {
                if (e.Column.FieldName == nameof(AttachmentFolderItem.IsSelected)) return;
                var row = _view.GetRow(e.RowHandle) as AttachmentFolderItem;
                if (row != null && !row.IsEnabled)
                {
                    e.Appearance.ForeColor = System.Drawing.Color.Gray;
                    e.Appearance.BackColor = System.Drawing.Color.FromArgb(246, 246, 246);
                }
            };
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
            RefreshMeta();
        }

        private void ApplyFilter()
        {
            var conditions = new System.Collections.Generic.List<string>();

            if (_cmbEmpresa.SelectedIndex > 0)
                conditions.Add($"[{nameof(AttachmentFolderItem.EmpresaCode)}] = '{_cmbEmpresa.Text}'");

            switch (_cmbTamanho.SelectedIndex)
            {
                case 1: conditions.Add($"[{nameof(AttachmentFolderItem.SizeGB)}] < 0.5"); break;
                case 2: conditions.Add($"[{nameof(AttachmentFolderItem.SizeGB)}] >= 0.5 and [{nameof(AttachmentFolderItem.SizeGB)}] <= 1"); break;
                case 3: conditions.Add($"[{nameof(AttachmentFolderItem.SizeGB)}] > 1"); break;
            }

            switch (_cmbData.SelectedIndex)
            {
                case 1: conditions.Add($"[{nameof(AttachmentFolderItem.LastModified)}] >= #{Now.AddDays(-30):MM/dd/yyyy}#"); break;
                case 2: conditions.Add($"[{nameof(AttachmentFolderItem.LastModified)}] >= #{Now.AddDays(-90):MM/dd/yyyy}#"); break;
                case 3: conditions.Add($"[{nameof(AttachmentFolderItem.LastModified)}] < #{Now.AddDays(-90):MM/dd/yyyy}#"); break;
            }

            _view.ActiveFilterString = conditions.Count > 0 ? string.Join(" and ", conditions) : string.Empty;
        }

        private void SetAll(bool value)
        {
            foreach (var item in _source.Where(i => i.IsEnabled)) item.IsSelected = value;
        }

        private void RefreshMeta()
        {
            int total = _source.Count;
            int sel = _source.Count(i => i.IsSelected);
            SetMeta($"{sel} de {total} pastas seleccionadas");
            SetMasterState(sel, total);
        }
    }
}
