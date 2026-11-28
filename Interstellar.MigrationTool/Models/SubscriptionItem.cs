namespace Interstellar.MigrationTool.Models
{
    /// <summary>A destination subscription (app instance) available to the authenticated Cegid Account.</summary>
    public class SubscriptionItem : ObservableModelBase
    {
        public string Id { get; set; }          // chave completa: workspace/organização-chave
        public string Name { get; set; }        // Description
        public string Status { get; set; }      // Activa
        public string Region { get; set; }      // não fornecido pela API de appinstances

        public string Key { get; set; }
        public string OrganizationKey { get; set; }
        public string WorkspaceKey { get; set; }

        private bool _isSelected;
        public bool IsSelected
        {
            get => _isSelected;
            set => SetField(ref _isSelected, value);
        }
    }
}
