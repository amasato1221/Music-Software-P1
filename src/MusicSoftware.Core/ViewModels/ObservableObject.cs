using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace MusicSoftware.Core.ViewModels;

/// <summary>プロパティ変更を画面へ通知する基底クラス。</summary>
public abstract class ObservableObject : INotifyPropertyChanged
{
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>値が変わった場合だけ設定して通知する。</summary>
    /// <returns>値が変わった場合 true</returns>
    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    /// <summary>プロパティ変更を通知する。</summary>
    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
