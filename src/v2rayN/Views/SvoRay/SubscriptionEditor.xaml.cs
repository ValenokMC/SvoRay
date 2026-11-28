using ServiceLib.Helper;

namespace v2rayN.Views.SvoRay;

/// <summary>
/// Edits one subscription over v2rayN's <see cref="SubEditViewModel"/>: the fields are filled from
/// its copy of the subscription, written back on "Save", and its SaveCmd stores them
/// (ConfigHandler.AddSubItem). The checks SaveCmd would only report as a notice of the classic
/// interface are made here first, so the panel can say what is wrong.
/// </summary>
public partial class SubscriptionEditor
{
    private readonly SubEditViewModel _viewModel;
    private bool _saving;

    public SubscriptionEditor(SubEditViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        Fill(viewModel.SelectedSource);

        togAuto.Click += (_, _) => rowInterval.IsEnabled = togAuto.IsChecked == true;
        btnSave.Click += async (_, _) => await SaveAsync();
        btnCancel.Click += (_, _) => Cancelled?.Invoke(this, EventArgs.Empty);
        pickPrev.AccessibleName = ResUI.SvoRaySubsPrev;
        pickNext.AccessibleName = ResUI.SvoRaySubsNext;
        Loaded += async (_, _) => await LoadProfilesAsync();
    }

    /// <summary>The subscription was stored.</summary>
    public event EventHandler? Saved;

    public event EventHandler? Cancelled;

    private sealed record IntervalChoice(int Minutes)
    {
        public override string ToString() => SubscriptionCardModel.FormatInterval(Minutes);
    }

    private void Fill(SubItem sub)
    {
        txtName.Text = sub.Remarks ?? string.Empty;
        txtUrl.Text = sub.Url ?? string.Empty;

        var interval = sub.AutoUpdateInterval;
        togAuto.IsChecked = interval > 0;
        rowInterval.IsEnabled = interval > 0;
        var shown = SvoRaySubscriptionInterval.WhenTurnedOn(interval);
        var intervals = SvoRaySubscriptionInterval.Choices(shown).Select(minutes => new IntervalChoice(minutes)).ToList();
        cmbInterval.ItemsSource = intervals;
        cmbInterval.SelectedItem = intervals.First(choice => choice.Minutes == shown);

        togEnabled.IsChecked = sub.Enabled;
        txtMoreUrl.Text = sub.MoreUrl ?? string.Empty;
        txtFilter.Text = sub.Filter ?? string.Empty;
        SubscriptionChoices.FillConvertTargets(cmbConvertTarget, sub.ConvertTarget);
        txtUserAgent.Text = sub.UserAgent ?? string.Empty;
        txtRequestHeaders.Text = sub.RequestHeaders ?? string.Empty;
        txtSort.Text = sub.Sort.ToString(CultureInfo.InvariantCulture);
        pickPrev.Text = _viewModel.PrevProfile ?? string.Empty;
        pickNext.Text = _viewModel.NextProfile ?? string.Empty;
        SubscriptionChoices.FillCores(cmbCustomCoreType, _viewModel.CustomCoreType);
        txtPreSocksPort.Text = sub.PreSocksPort?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        txtMemo.Text = sub.Memo ?? string.Empty;
    }

    private async Task LoadProfilesAsync()
    {
        try
        {
            var profiles = await AppManager.Instance.ProfileItems("") ?? [];
            pickPrev.Profiles = profiles;
            pickNext.Profiles = profiles;
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay subscription editor profiles", ex);
        }
    }

    private void ShowError(string message)
    {
        txtError.Text = message;
        txtError.Visibility = Visibility.Visible;
    }

    /// <summary>
    /// The checks of SubEditViewModel.SaveSubAsync that stop a save, plus the one it only reports
    /// (plain http to a public host, which "Add subscription" refuses too), and the two numbers.
    /// </summary>
    private string? Check(SubItem stored, out int sort, out int? socksPort)
    {
        sort = stored.Sort;
        socksPort = stored.PreSocksPort;
        if (txtName.Text.TrimEx().IsNullOrEmpty())
        {
            return ResUI.PleaseFillRemarks;
        }
        var url = txtUrl.Text.TrimEx();
        if (url.IsNotEmpty())
        {
            switch (SvoRaySubscriptionLink.Check(url))
            {
                case ESvoRaySubscriptionLinkCheck.NotALink:
                    return ResUI.InvalidUrlTip;

                case ESvoRaySubscriptionLinkCheck.Insecure:
                    return ResUI.SvoRaySubsInsecure;
            }
        }
        if (!HttpRequestHeadersHelper.TryParse(txtRequestHeaders.Text, out _))
        {
            return ResUI.SubRequestHeadersInvalid;
        }
        if (!SvoRaySubscriptionEdit.TryNumber(stored.Sort, txtSort.Text, out sort))
        {
            return ResUI.SvoRaySubsSortInvalid;
        }
        var portText = txtPreSocksPort.Text.TrimEx();
        if (portText != (stored.PreSocksPort?.ToString(CultureInfo.InvariantCulture) ?? string.Empty))
        {
            if (portText.IsNullOrEmpty())
            {
                socksPort = null;
            }
            else if (int.TryParse(portText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var port) && port is >= 1 and <= 65535)
            {
                socksPort = port;
            }
            else
            {
                return ResUI.SvoRaySubsPortInvalid;
            }
        }
        return null;
    }

    private async Task SaveAsync()
    {
        if (_saving)
        {
            return;
        }
        txtError.Visibility = Visibility.Collapsed;
        var sub = _viewModel.SelectedSource;
        if (Check(sub, out var sort, out var socksPort) is { } problem)
        {
            ShowError(problem);
            return;
        }

        // A field the user did not touch keeps its stored value exactly; an edited one is
        // trimmed, except the name filter, a regular expression where a space can matter.
        sub.Remarks = SvoRaySubscriptionEdit.Text(sub.Remarks, txtName.Text, trim: true);
        sub.Url = SvoRaySubscriptionEdit.Text(sub.Url, txtUrl.Text, trim: true);
        sub.AutoUpdateInterval = togAuto.IsChecked == true && cmbInterval.SelectedItem is IntervalChoice interval ? interval.Minutes : 0;
        sub.Enabled = togEnabled.IsChecked == true;
        sub.MoreUrl = SvoRaySubscriptionEdit.Text(sub.MoreUrl, txtMoreUrl.Text, trim: true);
        sub.Filter = SvoRaySubscriptionEdit.Text(sub.Filter, txtFilter.Text, trim: false);
        sub.ConvertTarget = SvoRaySubscriptionEdit.Text(sub.ConvertTarget, SubscriptionChoices.ValueOf(cmbConvertTarget), trim: false);
        sub.UserAgent = SvoRaySubscriptionEdit.Text(sub.UserAgent, txtUserAgent.Text, trim: true);
        sub.RequestHeaders = SvoRaySubscriptionEdit.Text(sub.RequestHeaders, txtRequestHeaders.Text, trim: true);
        sub.Sort = sort;
        sub.PreSocksPort = socksPort;
        sub.Memo = SvoRaySubscriptionEdit.Text(sub.Memo, txtMemo.Text, trim: false);
        _viewModel.PrevProfile = SvoRaySubscriptionEdit.Text(_viewModel.PrevProfile, pickPrev.Text, trim: true);
        _viewModel.NextProfile = SvoRaySubscriptionEdit.Text(_viewModel.NextProfile, pickNext.Text, trim: true);
        _viewModel.CustomCoreType = SvoRaySubscriptionEdit.Text(_viewModel.CustomCoreType, SubscriptionChoices.ValueOf(cmbCustomCoreType), trim: false) ?? string.Empty;

        // SaveCmd closes its window through RequestClose when the subscription was stored.
        var stored = false;
        void OnStored(object? sender, EventArgs e) => stored = true;
        _saving = true;
        btnSave.IsEnabled = false;
        _viewModel.RequestClose += OnStored;
        try
        {
            await CompletionOf(_viewModel.SaveCmd.Execute());
        }
        catch (Exception ex)
        {
            Logging.SaveLog("SvoRay subscription save", ex);
        }
        finally
        {
            _viewModel.RequestClose -= OnStored;
            _saving = false;
            btnSave.IsEnabled = true;
        }

        if (stored)
        {
            Saved?.Invoke(this, EventArgs.Empty);
        }
        else
        {
            ShowError(ResUI.SvoRaySubsSaveFailed);
        }
    }

    /// <summary>Waits for a command run to finish, as the view model's own windows do through their bindings.</summary>
    private static Task CompletionOf(IObservable<RxVoid> run)
    {
        var observer = new CompletionObserver();
        observer.Subscription = run.Subscribe(observer);
        return observer.Completion.Task;
    }

    private sealed class CompletionObserver : IObserver<RxVoid>
    {
        public TaskCompletionSource Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public IDisposable? Subscription { get; set; }

        public void OnNext(RxVoid value)
        {
        }

        public void OnCompleted()
        {
            Completion.TrySetResult();
            Subscription?.Dispose();
        }

        public void OnError(Exception error)
        {
            Completion.TrySetException(error);
            Subscription?.Dispose();
        }
    }
}
