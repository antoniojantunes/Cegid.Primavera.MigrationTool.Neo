namespace Interstellar.MigrationTool.Models
{
    /// <summary>Installation-wide configuration item (Priempre, perfis, parâmetros gerais).</summary>
    public class InstallationItem : ObservableModelBase, ISelectableItem
    {
        public string Id { get; set; }
        public string Label { get; set; }

        private bool _isSelected = true;
        public bool IsSelected
        {
            get => _isSelected;
            set => SetField(ref _isSelected, value);
        }
    }
}
