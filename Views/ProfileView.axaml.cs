using System.Text;
using Avalonia.Controls;

namespace SkillUp.Views;

public partial class ProfileView : UserControl
{
    public ProfileView() => InitializeComponent();

    /// <summary>
    /// Поле имени принимает только буквы, пробел и дефис — цифры и символы отбрасываются.
    /// </summary>
    private void OnNameTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (sender is not TextBox box) return;

        var text = box.Text ?? string.Empty;
        var clean = new StringBuilder(text.Length);
        var changed = false;
        foreach (var ch in text)
        {
            if (char.IsLetter(ch) || ch == ' ' || ch == '-')
                clean.Append(ch);
            else
                changed = true;
        }

        if (!changed) return;

        var caret = box.CaretIndex;
        var result = clean.ToString();
        var pos = caret - (text.Length - result.Length);
        box.Text = result;
        box.CaretIndex = System.Math.Clamp(pos, 0, result.Length);
    }
}
