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

    /// <summary>One entry of a selector: the stored value and what the user reads.</summary>
    private sealed record Choice(string Value, string Text)
    {
        public override string ToString() => Text;
    }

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
        FillChoices(cmbConvertTarget, Global.SubConvertTargets, sub.ConvertTarget);
        txtUserAgent.Text = sub.UserAgent ?? string.Empty;
        txtRequestHeaders.Text = sub.RequestHeaders ?? string.Empty;
        txtSort.Text = sub.Sort.ToString(CultureInfo.InvariantCulture);
        pickPrev.Text = _viewModel.PrevProfile ?? string.Empty;
        pickNext.Text = _viewModel.NextProfile ?? string.Empty;
        // As SubEditWindow: every core but v2rayN itself, and none.
        var cores = Utils.GetEnumNames<ECoreType>().Where(name => name != nameof(ECoreType.v2rayN)).Prepend(string.Empty);
        FillChoices(cmbCustomCoreType, cores, _viewModel.CustomCoreType);
        txtPreSocksPort.Text = sub.PreSocksPort?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        txtMemo.Text = sub.Memo ?? string.Empty;
    }

    /// <summary>The values, "None" for the empty one, and the stored value even when it is not among them.</summary>
    private static void FillChoices(System.Windows.Controls.ComboBox box, IEnumerable<string> values, string? current)
    {
        var list = values.Distinct().ToList();
        var value = current ?? string.Empty;
        if (!list.Contains(value))
        {
            list.Add(value);
        }
        var choices = list.Select(item => new Choice(item, item.IsNullOrEmpty() ? ResUI.SvoRaySubsNone : item)).ToList();
        box.ItemsSource = choices;
        box.SelectedItem = choices.First(choice => choice.Value == value);
    }

    private static string ValueOf(System.Windows.Controls.ComboBox box) => (box.SelectedItem as Choice)?.Value ?? string.Empty;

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

    /// <summary>The checks of SubEditViewModel.SaveSubAsync that stop a save, and the two numbers.</summary>
    private string? Check(out int sort, out int? socksPort)
    {
        sort = 0;
        socksPort = null;
        if (txtName.Text.TrimEx().IsNullOrEmpty())
        {
            return ResUI.PleaseFillRemarks;
        }
        var url = txtUrl.Text.TrimEx();
        if (url.IsNotEmpty() && Utils.TryUri(url) is null)
        {
            return ResUI.InvalidUrlTip;
        }
        if (!HttpRequestHeadersHelper.TryParse(txtRequestHeaders.Text, out _))
        {
            return ResUI.SubRequestHeadersInvalid;
        }
        var sortText = txtSort.Text.TrimEx();
        if (sortText.IsNotEmpty() && !int.TryParse(sortText, NumberStyles.Integer, CultureInfo.InvariantCulture, out sort))
        {
            return ResUI.SvoRaySubsSortInvalid;
        }
        var portText = txtPreSocksPort.Text.TrimEx();
        if (portText.IsNotEmpty())
        {
            if (!int.TryParse(portText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var port) || port is < 1 or > 65535)
            {
                return ResUI.SvoRaySubsPortInvalid;
            }
            socksPort = port;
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
        if (Check(out var sort, out var socksPort) is { } problem)
        {
            ShowError(problem);
            return;
        }

        var sub = _viewModel.SelectedSource;
        sub.Remarks = txtName.Text.TrimEx();
        sub.Url = txtUrl.Text.TrimEx();
        sub.AutoUpdateInterval = togAuto.IsChecked == true && cmbInterval.SelectedItem is IntervalChoice interval ? interval.Minutes : 0;
        sub.Enabled = togEnabled.IsChecked == true;
        sub.MoreUrl = txtMoreUrl.Text.TrimEx();
        sub.Filter = txtFilter.Text.TrimEx();
        sub.ConvertTarget = ValueOf(cmbConvertTarget);
        sub.UserAgent = txtUserAgent.Text.TrimEx();
        sub.RequestHeaders = txtRequestHeaders.Text.TrimEx();
        sub.Sort = sort;
        sub.PreSocksPort = socksPort;
        sub.Memo = txtMemo.Text.TrimEx();
        _viewModel.PrevProfile = pickPrev.Text;
        _viewModel.NextProfile = pickNext.Text;
        _viewModel.CustomCoreType = ValueOf(cmbCustomCoreType);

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
