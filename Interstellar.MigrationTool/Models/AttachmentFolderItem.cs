using System;
using System.Collections.Generic;
using System.Linq;

namespace Interstellar.MigrationTool.Models
{
    /// <summary>
    /// Anexos de uma empresa que dizem respeito a uma mesma tabela (ex.: Clientes, Vendas).
    /// Guarda o detalhe de cada anexo e a selecção feita ficheiro a ficheiro, que se mantém
    /// entre aberturas da janela de detalhe.
    /// </summary>
    public class AttachmentFolderItem : ObservableModelBase, ICompanyScopedItem, ISelectableItem
    {
        public string Id { get; set; }
        public string FolderName { get; set; }   // nome da tabela, ex.: Clientes

        public string EmpresaId { get; set; }
        public string EmpresaCode { get; set; }

        /// <summary>Todos os anexos desta tabela/empresa, com a selecção de cada um.</summary>
        public List<AttachmentFileItem> Files { get; } = new List<AttachmentFileItem>();

        // ---- filtro "a partir da data" -------------------------------------------------
        private DateTime? _sinceDate;
        public DateTime? SinceDate => _sinceDate;

        public IEnumerable<AttachmentFileItem> EligibleFiles =>
            Files.Where(f => !_sinceDate.HasValue || f.Date.Date >= _sinceDate.Value.Date);

        public int FileCount => Files.Count;
        public int EligibleCount => EligibleFiles.Count();
        public int SelectedCount => EligibleFiles.Count(f => f.IsSelected);

        /// <summary>Anexos que seguem para a migração (a linha tem de estar marcada e a empresa escolhida).</summary>
        public int EffectiveSelectedCount => IsEnabled && IsSelected ? SelectedCount : 0;

        public string CountLabel => $"{SelectedCount} de {EligibleCount}";

        // ---- espaço ocupado ------------------------------------------------------------------
        /// <summary>Espaço ocupado por todos os anexos elegíveis (com ficheiro em disco).</summary>
        public long TotalBytes => EligibleFiles.Sum(f => f.SizeBytes);
        /// <summary>Espaço ocupado pelos anexos elegíveis que estão seleccionados.</summary>
        public long SelectedBytes => EligibleFiles.Where(f => f.IsSelected).Sum(f => f.SizeBytes);
        /// <summary>Espaço que segue para a migração (linha marcada e empresa escolhida).</summary>
        public long EffectiveSelectedBytes => IsEnabled && IsSelected ? SelectedBytes : 0;
        public string SizeSummary => $"{SizeFormat.Format(SelectedBytes)} de {SizeFormat.Format(TotalBytes)}";

        public DateTime LastModified => Files.Count > 0 ? Files.Max(f => f.Date) : DateTime.MinValue;

        // ---- selecção da linha -----------------------------------------------------------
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

        /// <summary>Marcar/desmarcar a linha selecciona/desselecciona todos os anexos elegíveis.</summary>
        public void ApplyRowSelection(bool selected)
        {
            foreach (var file in Files)
                file.IsSelected = selected && IsEligible(file);
            SyncFromFiles();
        }

        /// <summary>Define a data mínima ("a partir de"); os anexos anteriores deixam de ficar seleccionados.</summary>
        public void ApplySince(DateTime? since)
        {
            _sinceDate = since;
            foreach (var file in Files.Where(f => f.IsSelected && !IsEligible(f)))
                file.IsSelected = false;
            SyncFromFiles();
            OnPropertyChanged(nameof(SinceDate));
        }

        /// <summary>Actualiza a linha depois de a selecção dos anexos ter sido alterada (ex.: na janela de detalhe).</summary>
        public void SyncFromFiles()
        {
            bool any = SelectedCount > 0;
            if (any && IsEnabled) SetSelectedQuietly(true);
            else if (!any) SetSelectedQuietly(false);

            OnPropertyChanged(nameof(SelectedCount));
            OnPropertyChanged(nameof(EligibleCount));
            OnPropertyChanged(nameof(EffectiveSelectedCount));
            OnPropertyChanged(nameof(CountLabel));
            OnPropertyChanged(nameof(TotalBytes));
            OnPropertyChanged(nameof(SelectedBytes));
            OnPropertyChanged(nameof(EffectiveSelectedBytes));
            OnPropertyChanged(nameof(SizeSummary));
        }

        private void SetSelectedQuietly(bool value)
        {
            if (_isSelected == value) return;
            _isSelected = value;
            OnPropertyChanged(nameof(IsSelected));
        }

        private bool IsEligible(AttachmentFileItem file) =>
            !_sinceDate.HasValue || file.Date.Date >= _sinceDate.Value.Date;
    }
}
