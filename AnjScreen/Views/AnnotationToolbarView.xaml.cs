using System.Windows;
using System.Windows.Controls;

namespace AnjScreen.Views;

/// <summary>Tool, color and thickness buttons. Vertical in the capture overlay, horizontal in the editor.</summary>
public partial class AnnotationToolbarView : UserControl
{
    public static readonly DependencyProperty OrientationProperty = DependencyProperty.Register(
        nameof(Orientation), typeof(Orientation), typeof(AnnotationToolbarView), new PropertyMetadata(Orientation.Horizontal));

    public AnnotationToolbarView()
    {
        InitializeComponent();
    }

    public Orientation Orientation
    {
        get => (Orientation)GetValue(OrientationProperty);
        set => SetValue(OrientationProperty, value);
    }
}
