using System;

namespace Interstellar.MigrationTool.Models
{
    /// <summary>A customized Primavera report (.rpt) tied to one company and one application option.</summary>
    public class ReportItem : ObservableModelBase, ICompanyScopedItem, ISelectableItem
    {
        public string Id { get; set; }
        public string FileName { get; set; }   // VND_ClientesPorVendedor.rpt
        public string Option { get; set; }     // Clientes, Fornecedores, Documentos de Vendas, ...

        public string EmpresaId { get; set; }  // e1, e2, e3
        public string EmpresaCode { get; set; }

        private bool _isSelected;
        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (!IsEnabled && value) return; // cannot select a disabled (unavailable) item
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
    }
}
