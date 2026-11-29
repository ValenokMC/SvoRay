using MaterialDesignColors;
using MaterialDesignColors.ColorManipulation;
using MaterialDesignThemes.Wpf;
using Microsoft.Win32;

namespace v2rayN.ViewModels;

public partial class ThemeSettingViewModel : MyReactiveObject
{
    private readonly PaletteHelper _paletteHelper = new();

    public BulkObservableCollection<Swatch> Swatches { get; } = [];

    [Reactive]
    public partial Swatch? SelectedSwatch { get; set; }

    [Reactive] public partial string CurrentTheme { get; set; }

    [Reactive] public partial int CurrentFontSize { get; set; }

    [Reactive] public partial string CurrentLanguage { get; set; }

    /// <summary>The font size App.xaml sets, which a size of 0 ("default") goes back to.</summary>
    private readonly double _defaultFontSize;

    public ThemeSettingViewModel()
    {
        _config = AppManager.Instance.Config;
        _defaultFontSize = Application.Current?.Resources["StdFontSize"] is double size ? size : 12;

        RegisterSystemColorSet(_config, ModifyTheme);

        BindingUI();
        RestoreUI();
    }

    private void RestoreUI()
    {
        ModifyTheme();
        ModifyFontSize();
        if (!_config.UiItem.ColorPrimaryName.IsNullOrEmpty())
        {
            var swatch = new SwatchesProvider().Swatches.FirstOrDefault(t => SvoRayAccentName.Same(t.Name, _config.UiItem.ColorPrimaryName));
            if (swatch?.ExemplarHue?.Color is not null)
            {
                ChangePrimaryColor(swatch.ExemplarHue.Color);
                SvoRayAdaptivePalette.Current.SetAccent(swatch.ExemplarHue.Color);
            }
        }
        else
        {
            // Until the user picks a colour, advanced mode takes SvoRay's accent, so the two
            // modes read as one app rather than SvoRay on top and stock v2rayN underneath.
            ChangePrimaryColor(DefaultAccent);
        }
    }

    private void BindingUI()
    {
        Swatches.AddRange(new SwatchesProvider().Swatches);
        if (!_config.UiItem.ColorPrimaryName.IsNullOrEmpty())
        {
            SelectedSwatch = Swatches.FirstOrDefault(t => SvoRayAccentName.Same(t.Name, _config.UiItem.ColorPrimaryName));
        }
        CurrentTheme = _config.UiItem.CurrentTheme;
        CurrentFontSize = _config.UiItem.CurrentFontSize;
        CurrentLanguage = _config.UiItem.CurrentLanguage;

        // "" is v2rayN's default, which follows the system: SvoRay's App page offers it as
        // "Default", so picking it is written like any other choice. Null is no choice (a combo
        // box whose list lacks the stored theme) and writes nothing: SvoRayThemeValue.ToSave.
        this.WhenAnyValue(x => x.CurrentTheme)
            .SubscribeAsync(async _ =>
             {
                 if (SvoRayThemeValue.ToSave(CurrentTheme, _config.UiItem.CurrentTheme) is { } theme)
                 {
                     _config.UiItem.CurrentTheme = theme;
                     ModifyTheme();
                     await ConfigHandler.SaveConfig(_config);
                 }
             });

        this.WhenAnyValue(x => x.SelectedSwatch)
             .Where(y => y != null && !y.Name.IsNullOrEmpty())
             .SubscribeAsync(async _ =>
             {
                 if (SelectedSwatch == null
                 || SelectedSwatch.Name.IsNullOrEmpty()
                 || SelectedSwatch.ExemplarHue == null
                 || SelectedSwatch.ExemplarHue?.Color == null)
                 {
                     return;
                 }
                 if (!SvoRayAccentName.Same(_config.UiItem.ColorPrimaryName, SelectedSwatch?.Name))
                 {
                     _config.UiItem.ColorPrimaryName = SelectedSwatch?.Name;
                     ChangePrimaryColor(SelectedSwatch.ExemplarHue.Color);
                     // SvoRay's window takes the colour as its accent too, adjusted to the theme.
                     SvoRayAdaptivePalette.Current.SetAccent(SelectedSwatch.ExemplarHue.Color);
                     await ConfigHandler.SaveConfig(_config);
                 }
             });

        // 0 is v2rayN's default size, which the App page offers as "Default".
        this.WhenAnyValue(x => x.CurrentFontSize)
              .Where(y => y >= 0)
              .SubscribeAsync(async _ =>
              {
                  if (_config.UiItem.CurrentFontSize != CurrentFontSize)
                  {
                      _config.UiItem.CurrentFontSize = CurrentFontSize;
                      ModifyFontSize();
                      await ConfigHandler.SaveConfig(_config);
                  }
              });

        this.WhenAnyValue(x => x.CurrentLanguage)
            .Where(y => y != null && !y.IsNullOrEmpty())
            .SubscribeAsync(async _ =>
            {
                if (CurrentLanguage.IsNotEmpty() && _config.UiItem.CurrentLanguage != CurrentLanguage)
                {
                    _config.UiItem.CurrentLanguage = CurrentLanguage;
                    Thread.CurrentThread.CurrentUICulture = new(CurrentLanguage);
                    await ConfigHandler.SaveConfig(_config);
                    NoticeManager.Instance.Enqueue(ResUI.NeedRebootTips);
                }
            });
    }

    public void ModifyTheme()
    {
        var baseTheme = CurrentTheme switch
        {
            nameof(ETheme.Dark) => BaseTheme.Dark,
            nameof(ETheme.Light) => BaseTheme.Light,
            _ => BaseTheme.Inherit,
        };

        var theme = _paletteHelper.GetTheme();
        theme.SetBaseTheme(baseTheme);
        _paletteHelper.SetTheme(theme);
        // SvoRay's window and the restyled advanced screens take SvoRay's colours for the theme
        // just resolved ("Default" and System resolve to Windows' light or dark above).
        var wasDark = SvoRayAdaptivePalette.Current.IsDark;
        SvoRayAdaptivePalette.Current.SetDark(theme.GetBaseTheme() == BaseTheme.Dark);
        if (wasDark != SvoRayAdaptivePalette.Current.IsDark && _config.UiItem.ColorPrimaryName.IsNullOrEmpty())
        {
            // SvoRay's own accent has a deeper shade on light surfaces; the classic screens take
            // it too. Only on a real switch: Windows sends many preference changes.
            ChangePrimaryColor(DefaultAccent);
        }

        WindowsUtils.SetDarkBorder(Application.Current.MainWindow, CurrentTheme);
    }

    /// <summary>SvoRay's own accent in the theme in use: the mint, a shade deeper when light.</summary>
    private static System.Windows.Media.Color DefaultAccent => SvoRayAdaptivePalette.Current.DefaultAccent;

    /// <summary>
    /// Takes no colour of v2rayN's list: the accent goes back to SvoRay's own, as on a fresh
    /// config, and the empty name is saved.
    /// </summary>
    public async Task UseDefaultAccentAsync()
    {
        SelectedSwatch = null;
        if (!_config.UiItem.ColorPrimaryName.IsNullOrEmpty())
        {
            _config.UiItem.ColorPrimaryName = string.Empty;
            ChangePrimaryColor(DefaultAccent);
            SvoRayAdaptivePalette.Current.SetAccent(null);
            await ConfigHandler.SaveConfig(_config);
        }
    }

    private void ModifyFontSize()
    {
        double size = CurrentFontSize;
        if (size < Global.MinFontSize)
        {
            // Unset (0, the default): App.xaml's size. At start-up nothing has changed it yet.
            size = _defaultFontSize;
        }

        Application.Current.Resources["StdFontSize"] = size;
        Application.Current.Resources["StdFontSize1"] = size + 1;
        Application.Current.Resources["StdFontSize-1"] = size - 1;
        // SvoRay's window scales its own sizes (titles, rows, captions) by the same setting.
        SvoRayTextScale.Current.Scale = SvoRayFontScale.For(CurrentFontSize);
    }

    public void ChangePrimaryColor(System.Windows.Media.Color color)
    {
        var theme = _paletteHelper.GetTheme();

        theme.PrimaryLight = new ColorPair(color.Lighten());
        theme.PrimaryMid = new ColorPair(color);
        theme.PrimaryDark = new ColorPair(color.Darken());

        _paletteHelper.SetTheme(theme);
    }

    public static void RegisterSystemColorSet(Config config, Action updateFunc)
    {
        SystemEvents.UserPreferenceChanged += (s, e) =>
        {
            if ((e.Category == UserPreferenceCategory.Color || e.Category == UserPreferenceCategory.General)
                && SvoRayThemeValue.FollowsSystem(config.UiItem.CurrentTheme))
            {
                updateFunc?.Invoke();
            }
        };
    }
}
