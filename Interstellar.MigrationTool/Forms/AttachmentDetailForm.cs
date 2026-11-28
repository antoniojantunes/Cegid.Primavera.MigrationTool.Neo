using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Repository;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Columns;
using DevExpress.XtraGrid.Views.Grid;
using Interstellar.MigrationTool.Models;

namespace Interstellar.MigrationTool.Forms
{
    /// <summary>
    /// Janela modal com o detalhe dos anexos de uma linha (tabela + empresa). Trabalha sobre uma cópia da
    /// selecção: "Guardar" grava-a na linha (para poder voltar a editar mais tarde); "Cancelar" descarta-a.
    /// </summary>
    public class AttachmentDetailForm : XtraForm
    {
        private readonly AttachmentFolderItem _item;
        private readonly BindingList<AttachmentFileItem> _working = new BindingList<AttachmentFileItem>();
        private readonly GridControl _grid = new GridControl { Dock = DockStyle.Fill };
        private readonly GridView _view;
        private readonly LabelControl _lblCount;
        private readonly SimpleButton _btnOpen;

        // tipos que executam código: nunca se abrem a partir da ferramenta
        private static readonly string[] BlockedExtensions =
        {
            ".exe", ".com", ".bat", ".cmd", ".msi", ".msp", ".scr", ".pif", ".lnk", ".url", ".vbs", ".vbe", ".js", ".jse",
            ".wsf", ".wsh", ".ps1", ".psm1", ".hta", ".jar", ".reg", ".cpl", ".dll", ".sys", ".appx", ".msix", ".application", ".gadget"
        };

        public AttachmentDetailForm(AttachmentFolderItem item)
        {
            _item = item;

            Text = $"Anexos — {item.FolderName} ({item.EmpresaCode})";
            ClientSize = new Size(920, 580);
            MinimumSize = new Size(720, 420);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            MaximizeBox = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }

            // cópia de trabalho dos anexos elegíveis (respeita o filtro "a partir de")
            foreach (var file in item.EligibleFiles.OrderByDescending(f => f.Date))
            {
                var copy = new AttachmentFileItem
                {
                    Id = file.Id, FileName = file.FileName, Description = file.Description,
                    RecordKey = file.RecordKey, Date = file.Date, User = file.User,
                    SizeBytes = file.SizeBytes, HasFile = file.HasFile, DiskPath = file.DiskPath,
                    IsSelected = file.IsSelected,
                };
                copy.PropertyChanged += (s, e) => RefreshCount();
                _working.Add(copy);
            }

            var intro = item.SinceDate.HasValue
                ? $"Anexos de \"{item.FolderName}\" a partir de {item.SinceDate.Value:dd/MM/yyyy}. Marque os que pretende migrar."
                : $"Anexos de \"{item.FolderName}\". Marque os que pretende migrar.";
            var lblIntro = new LabelControl
            {
                Text = intro, Dock = DockStyle.Top, AutoSizeMode = LabelAutoSizeMode.Vertical,
                Padding = new Padding(10, 10, 10, 6),
            };

            var search = new SearchControl { Dock = DockStyle.Fill, Client = _grid, Properties = { NullValuePrompt = "Filtrar anexos…" } };
            var btnAll = new SimpleButton { Text = "Todos", Width = 80, Dock = DockStyle.Right };
            var btnNone = new SimpleButton { Text = "Nenhum", Width = 80, Dock = DockStyle.Right };
            btnAll.Click += (s, e) => SetVisible(true);
            btnNone.Click += (s, e) => SetVisible(false);
            _btnOpen = new SimpleButton { Text = "Abrir anexo", Width = 110, Dock = DockStyle.Right, Enabled = false };
            _btnOpen.Click += (s, e) => OpenFocused();

            var tools = new Panel { Dock = DockStyle.Top, Height = 38, Padding = new Padding(10, 4, 10, 4) };
            tools.Controls.Add(search);
            tools.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 10 }); // espaço entre a pesquisa e os botões
            tools.Controls.Add(_btnOpen);
            tools.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 10 });
            tools.Controls.Add(btnAll);
            tools.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 6 });
            tools.Controls.Add(btnNone);

            _grid.ForceInitialize();
            _view = _grid.MainView as GridView;
            _view.OptionsView.ShowGroupPanel = false;
            _view.OptionsView.ShowFilterPanelMode = DevExpress.XtraGrid.Views.Base.ShowFilterPanelMode.Never;
            _view.OptionsBehavior.Editable = true;
            _view.OptionsSelection.EnableAppearanceFocusedCell = false;
            _grid.DataSource = _working;
            _view.FocusedRowChanged += (s, e) => UpdateOpenButton();
            _view.DoubleClick += View_DoubleClick;

            var colSel = _view.Columns.AddVisible(nameof(AttachmentFileItem.IsSelected), " ");
            colSel.Width = 30;
            colSel.ColumnEdit = new RepositoryItemCheckEdit();
            Col(nameof(AttachmentFileItem.FileName), "Ficheiro", 260);
            Col(nameof(AttachmentFileItem.Description), "Descrição", 220);
            Col(nameof(AttachmentFileItem.RecordKey), "Registo", 120);
            var colDate = Col(nameof(AttachmentFileItem.Date), "Data", 90);
            colDate.DisplayFormat.FormatType = DevExpress.Utils.FormatType.DateTime;
            colDate.DisplayFormat.FormatString = "dd/MM/yyyy";
            Col(nameof(AttachmentFileItem.User), "Utilizador", 100);
            var colSize = Col(nameof(AttachmentFileItem.SizeLabel), "Tamanho", 110);
            colSize.AppearanceCell.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;

            var gridHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 0, 10, 0) };
            gridHost.Controls.Add(_grid);

            _lblCount = new LabelControl { Dock = DockStyle.Left, AutoSizeMode = LabelAutoSizeMode.None, Width = 520 };
            _lblCount.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;
            var btnSave = new SimpleButton { Text = "Guardar", Width = 100, Dock = DockStyle.Right };
            var btnCancel = new SimpleButton { Text = "Cancelar", Width = 100, Dock = DockStyle.Right };
            btnSave.Click += (s, e) => { Commit(); DialogResult = DialogResult.OK; };
            btnCancel.Click += (s, e) => DialogResult = DialogResult.Cancel;

            var footer = new Panel { Dock = DockStyle.Bottom, Height = 46, Padding = new Padding(10, 8, 10, 8) };
            footer.Controls.Add(_lblCount);
            footer.Controls.Add(btnCancel);
            footer.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 8 });
            footer.Controls.Add(btnSave);

            Controls.Add(gridHost);
            Controls.Add(tools);
            Controls.Add(lblIntro);
            Controls.Add(footer);

            AcceptButton = btnSave;
            CancelButton = btnCancel;
            RefreshCount();
            Shown += (s, e) => UpdateOpenButton();
        }

        private void UpdateOpenButton()
        {
            var file = _view.GetFocusedRow() as AttachmentFileItem;
            _btnOpen.Enabled = file != null && file.HasFile && !string.IsNullOrEmpty(file.DiskPath) && File.Exists(file.DiskPath);
        }

        private void View_DoubleClick(object sender, EventArgs e)
        {
            var hit = _view.CalcHitInfo(_grid.PointToClient(Cursor.Position));
            if (!hit.InRow || hit.RowHandle < 0) return;
            if (hit.Column != null && hit.Column.FieldName == nameof(AttachmentFileItem.IsSelected)) return; // clique na caixa de marcação
            OpenFocused();
        }

        /// <summary>Abre o anexo com a aplicação por omissão do sistema (através de uma cópia temporária com o nome original).</summary>
        private void OpenFocused()
        {
            var file = _view.GetFocusedRow() as AttachmentFileItem;
            if (file == null) return;

            if (!file.HasFile || string.IsNullOrEmpty(file.DiskPath) || !File.Exists(file.DiskPath))
            {
                XtraMessageBox.Show("Este anexo não tem ficheiro na pasta de anexos, por isso não pode ser aberto.", "Abrir anexo",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var extension = Path.GetExtension(file.DiskPath).ToLowerInvariant();
            if (BlockedExtensions.Contains(extension))
            {
                XtraMessageBox.Show($"Por segurança, os ficheiros {extension} não são abertos a partir da ferramenta.", "Abrir anexo",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            try
            {
                // cópia temporária com o nome original: a aplicação mostra o nome certo e o original não é alterado
                var name = Path.GetFileName(string.IsNullOrWhiteSpace(file.FileName) ? file.DiskPath : file.FileName);
                foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
                if (!Path.HasExtension(name)) name += extension;

                var dir = Path.Combine(Path.GetTempPath(), "InterstellarMigration", "abrir", file.Id ?? Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(dir);
                var temp = Path.Combine(dir, name);
                File.Copy(file.DiskPath, temp, true);

                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(temp) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                XtraMessageBox.Show("Não foi possível abrir o anexo: " + ex.Message, "Abrir anexo", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private GridColumn Col(string field, string caption, int width)
        {
            var c = _view.Columns.AddVisible(field, caption);
            c.Width = width;
            c.OptionsColumn.AllowEdit = false;
            return c;
        }

        /// <summary>Marca/desmarca só os anexos visíveis (respeita o filtro de pesquisa).</summary>
        private void SetVisible(bool value)
        {
            for (int i = 0; i < _view.DataRowCount; i++)
                if (_view.GetRow(i) is AttachmentFileItem file) file.IsSelected = value;
        }

        private void RefreshCount()
        {
            long sel = _working.Where(f => f.IsSelected).Sum(f => f.SizeBytes);
            long total = _working.Sum(f => f.SizeBytes);
            _lblCount.Text = $"{_working.Count(f => f.IsSelected)} de {_working.Count} anexos seleccionados · " +
                             $"espaço: {SizeFormat.Format(sel)} de {SizeFormat.Format(total)}";
        }

        /// <summary>Grava a selecção na linha original.</summary>
        private void Commit()
        {
            _view.CloseEditor();
            var chosen = _working.ToDictionary(f => f.Id, f => f.IsSelected);
            foreach (var file in _item.EligibleFiles)
                if (chosen.TryGetValue(file.Id, out var selected)) file.IsSelected = selected;
            _item.SyncFromFiles();
        }
    }
}
