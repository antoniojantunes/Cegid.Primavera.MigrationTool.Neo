namespace Interstellar.MigrationTool.Models
{
    /// <summary>Represents one empresa (company / database) detected in the Primavera installation.</summary>
    public class CompanyItem : ObservableModelBase, ISelectableItem
    {
        public string Id { get; set; }          // e1, e2, e3
        public string Code { get; set; }        // DEMO_LDA
        public string Name { get; set; }        // Empresa Demo Lda.
        public string Status { get; set; } = "Activa";

        private bool _isSelected = true;
        public bool IsSelected
        {
            get => _isSelected;
            set => SetField(ref _isSelected, value);
        }

        public string DisplayLabel => $"{Code} — {Name}";
    }
}
