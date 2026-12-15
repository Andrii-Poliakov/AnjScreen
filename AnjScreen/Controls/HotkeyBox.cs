using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AnjScreen.Models;

namespace AnjScreen.Controls;

/// <summary>
/// A read-only text box that records a key combination when focused: press e.g. Ctrl+Alt+P and it shows
/// "Ctrl+Alt+P". Backspace or Delete alone clears it; Tab and Esc keep their usual meaning.
/// Invalid combinations (a letter without a modifier, a modifier on its own) are ignored.
/// </summary>
public sealed class HotkeyBox : TextBox
{
    public static readonly DependencyProperty HotkeyProperty = DependencyProperty.Register(
        nameof(Hotkey), typeof(Hotkey), typeof(HotkeyBox),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((HotkeyBox)d).UpdateText()));

    public HotkeyBox()
    {
        IsReadOnly = true;
        IsReadOnlyCaretVisible = false;
        IsUndoEnabled = false;
        ContextMenu = null;
        UpdateText();
    }

    public Hotkey? Hotkey
    {
        get => (Hotkey?)GetValue(HotkeyProperty);
        set => SetValue(HotkeyProperty, value);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var modifiers = CurrentModifiers();

        if (modifiers == HotkeyModifiers.None && key is Key.Tab or Key.Escape)
        {
            base.OnPreviewKeyDown(e); // keep keyboard navigation and dialog cancel
            return;
        }

        e.Handled = true;
        if (modifiers == HotkeyModifiers.None && key is Key.Back or Key.Delete)
        {
            Hotkey = null;
            return;
        }

        Record(key, modifiers);
    }

    protected override void OnPreviewKeyUp(KeyEventArgs e)
    {
        // Windows sends only a key-up for PrtScn.
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Snapshot)
        {
            e.Handled = true;
            Record(key, CurrentModifiers());
            return;
        }

        base.OnPreviewKeyUp(e);
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        Text = Hotkey is null ? "Press a shortcut…" : Hotkey.ToString();
        SelectAll();
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        UpdateText();
    }

    private void Record(Key key, HotkeyModifiers modifiers)
    {
        uint vk = (uint)KeyInterop.VirtualKeyFromKey(key);
        var candidate = new Hotkey(modifiers, vk);
        if (candidate.IsValid)
        {
            Hotkey = candidate;
            SelectAll();
        }
    }

    private static HotkeyModifiers CurrentModifiers()
    {
        var m = HotkeyModifiers.None;
        var k = Keyboard.Modifiers;
        if (k.HasFlag(ModifierKeys.Control)) m |= HotkeyModifiers.Control;
        if (k.HasFlag(ModifierKeys.Alt)) m |= HotkeyModifiers.Alt;
        if (k.HasFlag(ModifierKeys.Shift)) m |= HotkeyModifiers.Shift;
        if (k.HasFlag(ModifierKeys.Windows)) m |= HotkeyModifiers.Win;
        return m;
    }

    private void UpdateText() => Text = Hotkey?.ToString() ?? (IsKeyboardFocused ? "Press a shortcut…" : "None");
}
