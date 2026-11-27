namespace Interstellar.MigrationTool.Models
{
    /// <summary>A destination Interstellar subscription available to the authenticated Cegid Account.</summary>
    public class SubscriptionItem : ObservableModelBase
    {
        public string Id { get; set; }        // INT-PT-0117
        public string Name { get; set; }       // Demo Holding SGPS
        public string Status { get; set; }     // Activa / Staging
        public string Region { get; set; }     // West Europe

        private bool _isSelected;
        public bool IsSelected
        {
            get => _isSelected;
            set => SetField(ref _isSelected, value);
        }
    }
}
