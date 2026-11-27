namespace Interstellar.MigrationTool.Models
{
    /// <summary>A Primavera local user and whether it has a Cegid ID mapped.</summary>
    public class UserItem : ObservableModelBase, ISelectableItem
    {
        public string Id { get; set; }
        public string Username { get; set; }
        public string FullName { get; set; }
        public bool HasCegidId { get; set; }

        private bool _isSelected;
        public bool IsSelected
        {
            get => _isSelected;
            set => SetField(ref _isSelected, value);
        }

        public string DisplayLabel => $"{Username} — {FullName}";
        public string CegidBadge => HasCegidId ? "Cegid ID" : "Sem Cegid ID";
    }
}
