namespace Interstellar.MigrationTool.Models
{
    /// <summary>Minimal contract for any item that can be checked on/off in a grid-backed artifact card.</summary>
    public interface ISelectableItem
    {
        bool IsSelected { get; set; }
    }
}
