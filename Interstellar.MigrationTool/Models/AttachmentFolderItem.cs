using System;

namespace Interstellar.MigrationTool.Models
{
    /// <summary>A folder of attachments belonging to one company.</summary>
    public class AttachmentFolderItem : ObservableModelBase, ICompanyScopedItem, ISelectableItem
    {
        public string Id { get; set; }
        public string FolderName { get; set; }   // Documentos Comerciais
        public int FileCount { get; set; }
        public double SizeGB { get; set; }
        public DateTime LastModified { get; set; }

        public string EmpresaId { get; set; }
        public string EmpresaCode { get; set; }

        private bool _isSelected;
        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (!IsEnabled && value) return;
                SetField(ref _isSelected, value);
            }
        }

        private bool _isEnabled = true;
        public bool IsEnabled
        {
            get => _isEnabled;
            set => SetField(ref _isEnabled, value);
        }

        public bool WasSelectedBeforeDisable { get; set; }

        public string AvailabilityLabel => IsEnabled ? string.Empty : "Empresa não seleccionada";
        public string SizeLabel => SizeGB >= 1
            ? $"{SizeGB:0.0} GB"
            : $"{SizeGB * 1024:0} MB";
        public string SummaryLabel => $"{FolderName} ({FileCount} ficheiros · {SizeLabel})";
    }
}
