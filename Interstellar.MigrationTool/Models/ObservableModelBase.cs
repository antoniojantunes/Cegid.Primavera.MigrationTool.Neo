using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Interstellar.MigrationTool.Models
{
    /// <summary>
    /// Base class for every selectable item shown in a DevExpress GridControl.
    /// Implementing INotifyPropertyChanged lets BindingList&lt;T&gt; auto-refresh
    /// bound grids whenever a property (e.g. IsSelected) changes from code.
    /// </summary>
    public abstract class ObservableModelBase : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        protected bool SetField<T>(ref T field, T value, [CallerMemberName] string propertyName = null)
        {
            if (Equals(field, value)) return false;
            field = value;
            OnPropertyChanged(propertyName);
            return true;
        }
    }
}
