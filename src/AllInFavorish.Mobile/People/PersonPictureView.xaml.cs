using AllInFavorish.Core.People;
using Microsoft.Maui.Controls.Shapes;

namespace AllInFavorish.Mobile.People;

/// <summary>Shows a person's picture in a circle, or their initials on a color when they have none.</summary>
/// <remarks>A screen reader skips it, so the name must be beside it.</remarks>
public partial class PersonPictureView : ContentView
{
    /// <summary>Identifies <see cref="Person"/>.</summary>
    public static readonly BindableProperty PersonProperty = BindableProperty.Create(
        nameof(Person), typeof(string), typeof(PersonPictureView), string.Empty, propertyChanged: OnChanged);

    /// <summary>Identifies <see cref="Picture"/>.</summary>
    public static readonly BindableProperty PictureProperty = BindableProperty.Create(
        nameof(Picture), typeof(string), typeof(PersonPictureView), propertyChanged: OnChanged);

    /// <summary>Identifies <see cref="Diameter"/>.</summary>
    public static readonly BindableProperty DiameterProperty = BindableProperty.Create(
        nameof(Diameter), typeof(double), typeof(PersonPictureView), 40d, propertyChanged: OnChanged);

    // The dark initials are easy to read on each of these, in the light and the dark theme.
    private static readonly Color[] Colors =
    [
        Color.FromArgb("#CFE3FA"), Color.FromArgb("#FFE3A3"), Color.FromArgb("#CDEBD6"),
        Color.FromArgb("#F9D3D3"), Color.FromArgb("#E2D6F5"), Color.FromArgb("#CFECEF"),
    ];

    /// <summary>Creates the view.</summary>
    public PersonPictureView()
    {
        InitializeComponent();
        Show();
    }

    /// <summary>Gets or sets the person's name.</summary>
    public string Person
    {
        get => (string)GetValue(PersonProperty);
        set => SetValue(PersonProperty, value);
    }

    /// <summary>Gets or sets the name of the picture, or null for the initials.</summary>
    public string? Picture
    {
        get => (string?)GetValue(PictureProperty);
        set => SetValue(PictureProperty, value);
    }

    /// <summary>Gets or sets the width and height.</summary>
    public double Diameter
    {
        get => (double)GetValue(DiameterProperty);
        set => SetValue(DiameterProperty, value);
    }

    private static void OnChanged(BindableObject bindable, object oldValue, object newValue) => ((PersonPictureView)bindable).Show();

    private void Show()
    {
        Circle.WidthRequest = Circle.HeightRequest = Diameter;
        Circle.StrokeShape = new RoundRectangle { CornerRadius = Diameter / 2 };
        Circle.BackgroundColor = Colors[PersonPicture.ColorOf(Person ?? string.Empty, Colors.Length)];
        Letters.FontSize = Diameter * 0.4;
        Letters.Text = PersonPicture.Initials(Person ?? string.Empty);
        Drawing.Source = PersonPicture.IsName(Picture) ? ImageSource.FromFile($"{Picture}.png") : null;
    }
}
