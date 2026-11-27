using System;
using System.Linq;
using System.Windows.Forms;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using Interstellar.MigrationTool.Models;

namespace Interstellar.MigrationTool.Controls
{
    /// <summary>
    /// Generic artifact card for item lists that do NOT need per-company filtering
    /// (Empresas, Dados da instalação, Utilizadores). Hosts a GridControl whose
    /// columns are configured by the caller, plus the standard "Todos"/"Nenhum"
    /// actions and live meta/master-checkbox updates.
    /// </summary>
    public class SimpleListCard<T> : ArtifactCardBase where T : class, ISelectableItem
    {
        public GridControl Grid { get; } = new GridControl { Dock = DockStyle.Fill };
        public GridView View { get; }

        private System.ComponentModel.BindingList<T> _source;
        private readonly string _metaSuffix;
        private readonly Panel _toolbar;

        public SimpleListCard(string icon, string title, string metaSuffix, Action<GridView> configureColumns)
            : base(icon, title)
        {
            _metaSuffix = metaSuffix;
            Grid.ForceInitialize();
            View = Grid.MainView as GridView;
            View.OptionsView.ShowGroupPanel = false;
            View.OptionsView.ShowIndicator = false;
            View.OptionsBehavior.Editable = true;
            View.OptionsSelection.EnableAppearanceFocusedCell = false;
            configureColumns(View);

            _toolbar = new Panel { Dock = DockStyle.Top, Height = 32 };
            var btnAll = new DevExpress.XtraEditors.SimpleButton { Text = "Todos", Width = 70, Left = 0, Top = 2 };
            var btnNone = new DevExpress.XtraEditors.SimpleButton { Text = "Nenhum", Width = 70, Left = 76, Top = 2 };
            btnAll.Click += (s, e) => SetAll(true);
            btnNone.Click += (s, e) => SetAll(false);
            _toolbar.Controls.Add(btnAll);
            _toolbar.Controls.Add(btnNone);

            ContentPanel.Controls.Add(Grid);
            ContentPanel.Controls.Add(_toolbar);

            MasterToggled += (s, on) => SetAll(on);
        }

        public void Bind(System.ComponentModel.BindingList<T> source)
        {
            _source = source;
            Grid.DataSource = source;
            source.ListChanged += (s, e) => RefreshMeta();
            RefreshMeta();
        }

        private void SetAll(bool value)
        {
            foreach (var item in _source) item.IsSelected = value;
        }

        private void RefreshMeta()
        {
            if (_source == null) return;
            int total = _source.Count;
            int sel = _source.Count(i => i.IsSelected);
            SetMeta($"{sel} de {total} {_metaSuffix}");
            SetMasterState(sel, total);
        }
    }
}
