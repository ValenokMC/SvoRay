using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace v2rayN.Views.SvoRay;

/// <summary>
/// The Subscriptions section; see the page contract in SvoRayPage.cs. The cards are rebuilt from
/// the database each time the page comes up and after every action on it. Adding and removing go
/// through the home screen's code (<see cref="ISvoRaySubscriptionActions"/>); editing reuses
/// v2rayN's SubEditViewModel in the side panel (<see cref="SubscriptionEditor"/>).
/// </summary>
public partial class SubscriptionsPage
{
    private bool _busy;

    public SubscriptionsPage()
    {
        InitializeComponent();
        btnAdd.Click += BtnAdd_Click;
        btnUpdateAll.Click += async (_, _) => await UpdateAsync(null);
    }

    private ISvoRaySubscriptionActions? Actions => Shell as ISvoRaySubscriptionActions;

    /// <summary>The route chosen at the top, for every update started on this page.</summary>
    private bool ViaProxy => rdoViaVpn.IsChecked == true;

    protected internal override void OnShown()
    {
        _ = RefreshCardsAsync();
    }

    /// <summary>Reads the subscriptions again, with their server counts, and rebuilds the cards.</summary>
    private async Task RefreshCardsAsync()
    {
        try
        {
            var subs = await AppManager.Instance.SubItems() ?? [];
            var profiles = await AppManager.Instance.ProfileItems("") ?? [];
            var counts = profiles
                .Where(profile => profile.Subid.IsNotEmpty())
                .GroupBy(profile => profile.Subid)
                .ToDictionary(group => group.Key, group => group.Count());
            var now = DateTimeOffset.Now;
            var cards = subs
                .Select(sub => new SubscriptionCardModel(sub, SvoRaySubscriptionCard.For(sub, counts.GetValueOrDefault(sub.Id), now)))
                .ToList();
            lstCards.ItemsSource = cards;
            bdEmpty.Visibility = cards.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            // With nothing to update, the button would only report a failed download.
            btnUpdateAll.IsEnabled = cards.Count > 0;
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay subscriptions page refresh", ex);
        }
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        Toolbar.IsEnabled = !busy;
        lstCards.IsEnabled = !busy;
        rotUpdateAll.BeginAnimation(RotateTransform.AngleProperty, busy
            ? new DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.9)) { RepeatBehavior = RepeatBehavior.Forever }
            : null);
    }

    private static SubscriptionCardModel? CardOf(object sender) => (sender as FrameworkElement)?.DataContext as SubscriptionCardModel;

    #region Update

    private async void BtnUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (CardOf(sender) is { } card)
        {
            await UpdateAsync(card.Id);
        }
    }

    /// <summary>One subscription, or every one for a null <paramref name="subId"/>.</summary>
    private async Task UpdateAsync(string? subId)
    {
        if (_busy || Actions is not { } actions)
        {
            return;
        }
        SetBusy(true);
        try
        {
            var updated = await actions.UpdateSubscriptionsAsync(subId, ViaProxy);
            Shell?.ShowStatus(updated ? ResUI.SvoRayServerListUpdated : ResUI.SvoRaySubscriptionDownloadFailed, !updated);
        }
        finally
        {
            SetBusy(false);
            await RefreshCardsAsync();
        }
    }

    #endregion Update

    #region Add

    private void BtnAdd_Click(object sender, RoutedEventArgs e)
    {
        var form = new SubscriptionAddForm();
        form.AddRequested += async (_, url) =>
        {
            if (Actions is not { } actions)
            {
                return;
            }
            form.SetBusy(true);
            SetBusy(true);
            try
            {
                if (await actions.AddSubscriptionAsync(url))
                {
                    form.Clear();
                    Shell?.CloseEditor();
                    Shell?.ShowStatus(ResUI.SvoRayServerListUpdated, false);
                }
                else
                {
                    form.ShowError(ResUI.SvoRayImportFailed);
                }
            }
            finally
            {
                form.SetBusy(false);
                SetBusy(false);
                await RefreshCardsAsync();
            }
        };
        // The private link must not stay in the form once the panel is gone.
        Shell?.ShowEditor(ResUI.SvoRaySubsAdd, form, form.Clear);
    }

    #endregion Add

    #region Share, edit, remove

    private void BtnShare_Click(object sender, RoutedEventArgs e)
    {
        if (CardOf(sender) is not { } card)
        {
            return;
        }
        if (card.Url.IsNullOrEmpty())
        {
            Shell?.ShowStatus(ResUI.SvoRaySubsNoLink, true);
            return;
        }
        Shell?.ShowEditor(string.Format(ResUI.SvoRaySubsShareTitle, card.Title), new SubscriptionSharePanel(card.Url, Shell));
    }

    private async void BtnEdit_Click(object sender, RoutedEventArgs e)
    {
        if (CardOf(sender) is not { } card)
        {
            return;
        }
        try
        {
            // A fresh copy: the automatic update may have written the row since the cards were built.
            var sub = await AppManager.Instance.GetSubItem(card.Id);
            if (sub is null)
            {
                await RefreshCardsAsync();
                return;
            }
            var editor = new SubscriptionEditor(new SubEditViewModel(sub));
            editor.Saved += async (_, _) =>
            {
                Shell?.CloseEditor();
                Shell?.ShowStatus(ResUI.SvoRaySubsSaved, false);
                if (Actions is { } actions)
                {
                    await actions.ApplySubscriptionEditAsync();
                }
                await RefreshCardsAsync();
            };
            editor.Cancelled += (_, _) => Shell?.CloseEditor();
            Shell?.ShowEditor(card.Title, editor);
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay subscription editor", ex);
        }
    }

    private async void BtnRemove_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || CardOf(sender) is not { } card || Actions is not { } actions)
        {
            return;
        }
        // The home screen's question and removal; it reports the result itself.
        await actions.RemoveSubscriptionAsync(card.Id, card.Title, card.ServerCount);
        await RefreshCardsAsync();
    }

    #endregion Share, edit, remove
}

/// <summary>One card on the Subscriptions page: <see cref="SvoRaySubscriptionCard"/> put into words.</summary>
public sealed class SubscriptionCardModel
{
    public SubscriptionCardModel(SubItem sub, SvoRaySubscriptionCard card)
    {
        Id = sub.Id;
        Url = sub.Url ?? string.Empty;
        Title = card.Title;
        ServerCount = card.ServerCount;
        ServersText = string.Format(ResUI.SvoRaySubsServers, card.ServerCount);

        var units = ResUI.SvoRayByteUnits;
        if (card.Usage is { } usage)
        {
            UsageText = card.RemainingBytes is { } remaining
                ? string.Format(ResUI.SvoRaySubsRemaining, SvoRaySubscriptionUsage.FormatBytes(remaining, units),
                    SvoRaySubscriptionUsage.FormatBytes(usage.Total, units))
                : string.Format(ResUI.SvoRayUsageNoLimit, SvoRaySubscriptionUsage.FormatBytes(usage.Used, units));
        }
        UsageBrush = card.IsLowOnTraffic ? SvoRayPalette.Warning : SvoRayPalette.TextSecondary;

        if (card.ExpiresAt is { } expiresAt)
        {
            var date = expiresAt.ToLocalTime().ToString("d", CultureInfo.CurrentCulture);
            ExpiryText = card.IsExpired
                ? string.Format(ResUI.SvoRaySubsExpired, date)
                : string.Format(ResUI.SvoRaySubsExpires, date, card.DaysLeft);
        }
        ExpiryBrush = card.IsExpired ? SvoRayPalette.Danger
            : card.ExpiresSoon ? SvoRayPalette.Warning
            : SvoRayPalette.TextSecondary;

        var update = card.Update switch
        {
            ESvoRaySubscriptionUpdate.Automatic => string.Format(ResUI.SvoRaySubsAutoEvery, FormatInterval(card.IntervalMinutes)),
            ESvoRaySubscriptionUpdate.Manual => ResUI.SvoRaySubsAutoOff,
            _ => ResUI.SvoRaySubsUpdatesOff
        };
        RefreshText = card.LastUpdated is { } updated
            ? string.Format(ResUI.SvoRaySubsUpdated, updated.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)) + " · " + update
            : update;

        UpdateName = $"{ResUI.SvoRaySubsUpdate}: {Title}";
        ShareName = $"{ResUI.SvoRaySubsShare}: {Title}";
        EditName = $"{ResUI.SvoRaySubsEdit}: {Title}";
        RemoveName = $"{ResUI.SvoRayRemove}: {Title}";
    }

    public string Id { get; }

    /// <summary>The private link; only the share panel shows it.</summary>
    public string Url { get; }

    public string Title { get; }
    public int ServerCount { get; }
    public string ServersText { get; }
    public string? UsageText { get; }
    public Brush UsageBrush { get; }
    public Visibility UsageVisibility => UsageText is null ? Visibility.Collapsed : Visibility.Visible;
    public string? ExpiryText { get; }
    public Brush ExpiryBrush { get; }
    public Visibility ExpiryVisibility => ExpiryText is null ? Visibility.Collapsed : Visibility.Visible;
    public string RefreshText { get; }

    // Names for screen readers: four buttons per card would otherwise all read the same.
    public string UpdateName { get; }
    public string ShareName { get; }
    public string EditName { get; }
    public string RemoveName { get; }

    /// <summary>"6 h", or "45 min" for an interval that is not whole hours.</summary>
    public static string FormatInterval(int minutes)
    {
        return SvoRaySubscriptionInterval.IsWholeHours(minutes)
            ? string.Format(ResUI.SvoRaySubsHours, minutes / 60)
            : string.Format(ResUI.SvoRaySubsMinutes, minutes);
    }
}
