using System.Windows.Input;
using AnjScreen.Editing;
using AnjScreen.ViewModels;

namespace AnjScreen.Controls;

/// <summary>
/// Single-letter tool shortcuts (V, P, L, A, R, O, H, T, N, B, and C in the editor). WPF key bindings refuse letter keys without a
/// modifier, so windows forward their key presses here.
/// </summary>
public static class ToolShortcuts
{
    public static bool TryHandle(KeyEventArgs e, AnnotationToolbarViewModel tools)
    {
        if (Keyboard.Modifiers != ModifierKeys.None || e.OriginalSource is System.Windows.Controls.Primitives.TextBoxBase)
        {
            return false;
        }

        ToolKind? tool = e.Key switch
        {
            Key.V => ToolKind.Select,
            Key.P => ToolKind.Pen,
            Key.L => ToolKind.Line,
            Key.A => ToolKind.Arrow,
            Key.R => ToolKind.Rectangle,
            Key.O => ToolKind.Ellipse,
            Key.H => ToolKind.Highlighter,
            Key.T => ToolKind.Text,
            Key.N => ToolKind.Step,
            Key.B => ToolKind.Redact,
            Key.C when tools.AllowsCrop => ToolKind.Crop,
            _ => null,
        };

        if (tool is null)
        {
            return false;
        }

        tools.SelectToolCommand.Execute(tool.Value);
        return true;
    }
}
