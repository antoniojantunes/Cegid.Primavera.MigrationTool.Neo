namespace Interstellar.MigrationTool.Models
{
    /// <summary>
    /// Contract shared by every artifact item that belongs to a specific company
    /// (Reportes customizados, Anexos). Allows CompanyDependencyService to enable/
    /// disable and restore selection generically, regardless of concrete type.
    /// </summary>
    public interface ICompanyScopedItem
    {
        string EmpresaId { get; }
        string EmpresaCode { get; set; }
        bool IsSelected { get; set; }
        bool IsEnabled { get; set; }
        bool WasSelectedBeforeDisable { get; set; }
    }
}
