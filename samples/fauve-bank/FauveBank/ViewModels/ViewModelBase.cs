using CommunityToolkit.Mvvm.ComponentModel;
using FauveBank.Services;

namespace FauveBank.ViewModels;

public abstract class ViewModelBase : ObservableObject
{
    /// <summary>Money inside a sentence. Standalone amounts use MoneyText, which masks itself.</summary>
    protected static string M(decimal value, bool cents = false, bool sign = false) =>
        Privacy.Hidden ? "€" + Money.Mask : Money.Format(value, sign, cents);
}
