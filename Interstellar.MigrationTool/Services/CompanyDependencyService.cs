using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using Interstellar.MigrationTool.Models;

namespace Interstellar.MigrationTool.Services
{
    /// <summary>
    /// Mirrors refreshCompanyDependencies() from the HTML prototype: whenever an
    /// empresa (company) is deselected in "Empresas (BDs)", every Reporte/Anexo
    /// tied to that empresa becomes unavailable (unchecked + disabled). When the
    /// empresa is selected again, items the user had previously picked are restored.
    /// Itens sem empresa (EmpresaId vazio, ex.: reportes globais) ficam sempre disponíveis.
    /// </summary>
    public class CompanyDependencyService
    {
        private readonly IList<CompanyItem> _companies;
        private readonly IEnumerable<ICompanyScopedItem>[] _dependentSets;

        public CompanyDependencyService(IList<CompanyItem> companies, params IEnumerable<ICompanyScopedItem>[] dependentSets)
        {
            _companies = companies;
            _dependentSets = dependentSets;

            Attach();
        }

        /// <summary>(Re)liga os handlers às empresas actuais — chamar depois de recarregar as listas.</summary>
        public void Attach()
        {
            foreach (var company in _companies)
            {
                company.PropertyChanged -= OnCompanyPropertyChanged;
                company.PropertyChanged += OnCompanyPropertyChanged;
            }

            Refresh(); // apply baseline state immediately (no-op while all companies are selected)
        }

        private void OnCompanyPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(CompanyItem.IsSelected))
                Refresh();
        }

        public void Refresh()
        {
            var selectedCompanyIds = new HashSet<string>(_companies.Where(c => c.IsSelected).Select(c => c.Id));

            foreach (var set in _dependentSets)
            {
                foreach (var item in set)
                {
                    bool companyOn = string.IsNullOrEmpty(item.EmpresaId) || selectedCompanyIds.Contains(item.EmpresaId);

                    if (!companyOn)
                    {
                        if (item.IsEnabled)
                        {
                            // transitioning enabled -> disabled: remember the user's choice first
                            item.WasSelectedBeforeDisable = item.IsSelected;
                            if (item.IsSelected)
                                item.IsSelected = false;
                        }
                        item.IsEnabled = false;
                    }
                    else
                    {
                        if (!item.IsEnabled && item.WasSelectedBeforeDisable)
                            item.IsSelected = true;
                        item.IsEnabled = true;
                    }
                }
            }
        }
    }
}
