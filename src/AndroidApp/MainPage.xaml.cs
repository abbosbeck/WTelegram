using Application.Sessions;
using Domain.Downloads;
using Infrastructure.Downloads;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.ApplicationModel.DataTransfer;
using Microsoft.Maui.Storage;

namespace WTelegram.AndroidApp;

public partial class MainPage : ContentPage
{
    private readonly AndroidTelegramClient _telegram;
    private readonly List<TelegramService.ChatInfo> _chats = [];
    private readonly List<MediaChoice> _chatMedia = [];
    private readonly List<MediaChoice> _storyMedia = [];
    private TelegramService.ChatInfo? _selectedChat;
    private MediaItem? _linkMedia;
    private string? _lastDownloadPath;
    private bool _startupInitialized;

    public MainPage(AndroidTelegramClient telegram)
    {
        InitializeComponent();
        _telegram = telegram;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_startupInitialized) return;
        _startupInitialized = true;

        try
        {
            ApiIdEntry.Text = Preferences.Default.Get("telegram_api_id", string.Empty);
            ApiHashEntry.Text = await SecureStorage.Default.GetAsync("telegram_api_hash");
        }
        catch (Exception ex)
        {
            SetStatus($"Couldn't load saved Telegram settings: {ex.Message}", true);
            return;
        }

        if (int.TryParse(ApiIdEntry.Text, out var apiId) && apiId > 0 && !string.IsNullOrWhiteSpace(ApiHashEntry.Text))
            await ConnectAsync(apiId, ApiHashEntry.Text.Trim());
    }

    private void OnToggleApiHashVisibilityClicked(object? sender, EventArgs e)
    {
        ApiHashEntry.IsPassword = !ApiHashEntry.IsPassword;
        ApiHashVisibilityButton.Text = ApiHashEntry.IsPassword ? "Show" : "Hide";
    }

    private async void OnConnectClicked(object? sender, EventArgs e)
    {
        if (!int.TryParse(ApiIdEntry.Text, out var apiId) || apiId <= 0)
        {
            SetStatus("Enter a valid Telegram API ID from my.telegram.org.", true);
            return;
        }

        var apiHash = ApiHashEntry.Text?.Trim();
        if (string.IsNullOrWhiteSpace(apiHash))
        {
            SetStatus("Enter your Telegram API hash.", true);
            return;
        }

        await ConnectAsync(apiId, apiHash);
    }

    private async Task ConnectAsync(int apiId, string apiHash)
    {
        ConnectButton.IsEnabled = false;
        try
        {
            await SecureStorage.Default.SetAsync("telegram_api_hash", apiHash);
            Preferences.Default.Set("telegram_api_id", apiId.ToString());
            await _telegram.ConfigureAsync(apiId, apiHash);
            CredentialsPanel.IsVisible = false;

            if (await _telegram.HasSavedSessionAsync())
            {
                SetStatus("Restoring your Telegram session…");
                try
                {
                    await _telegram.ConnectWithSavedSessionAsync();
                    ShowDashboard();
                    await RefreshChatsAsync();
                }
                catch (Exception ex)
                {
                    if (await _telegram.HasSavedSessionAsync()) throw;
                    SetStatus($"Your previous session expired. Sign in again. {ex.Message}", true);
                    BeginLogin();
                }
            }
            else
            {
                BeginLogin();
            }
        }
        catch (Exception ex)
        {
            CredentialsPanel.IsVisible = true;
            SetStatus($"Couldn't connect: {ex.Message}", true);
        }
        finally
        {
            ConnectButton.IsEnabled = true;
        }
    }

    private void BeginLogin()
    {
        try
        {
            var loginTask = _telegram.BeginLogin();
            MonitorLoginFailure(loginTask);
            CredentialsPanel.IsVisible = false;
            PhoneStep.IsVisible = true;
            CodeStep.IsVisible = false;
            PasswordStep.IsVisible = false;
            CancelLoginButton.IsVisible = true;
            SetStatus("Enter your phone number to receive a Telegram sign-in code.");
        }
        catch (Exception ex)
        {
            SetStatus($"Couldn't start sign in: {ex.Message}", true);
        }
    }

    private void MonitorLoginFailure(Task<WTelegram.Client> loginTask)
    {
        _ = loginTask.ContinueWith(completed =>
        {
            if (!completed.IsFaulted) return;
            var error = completed.Exception?.GetBaseException();
            MainThread.BeginInvokeOnMainThread(() =>
            {
                if (!ReferenceEquals(_telegram.LoginTask, loginTask) || Dashboard.IsVisible) return;
                PhoneStep.IsVisible = false;
                CodeStep.IsVisible = false;
                PasswordStep.IsVisible = false;
                CancelLoginButton.IsVisible = false;
                CredentialsPanel.IsVisible = true;
                ConnectButton.IsVisible = true;
                SetStatus($"Sign in failed: {error?.Message ?? "Unknown Telegram error."}", true);
            });
        }, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
    }

    private void OnSubmitPhoneClicked(object? sender, EventArgs e)
    {
        var phone = PhoneEntry.Text?.Trim();
        if (string.IsNullOrWhiteSpace(phone))
        {
            SetStatus("Enter your phone number, including the country code.", true);
            return;
        }

        var login = RequireLogin();
        if (login is null) return;
        login.SubmitPhone(phone);
        PhoneEntry.Text = string.Empty;
        PhoneStep.IsVisible = false;
        CodeStep.IsVisible = true;
        SetStatus("Check Telegram for the verification code, then enter it here.");
    }

    private async void OnSubmitCodeClicked(object? sender, EventArgs e)
    {
        var code = CodeEntry.Text?.Trim();
        if (string.IsNullOrWhiteSpace(code))
        {
            SetStatus("Enter the verification code from Telegram.", true);
            return;
        }

        var login = RequireLogin();
        var loginTask = _telegram.LoginTask;
        if (login is null || loginTask is null) return;

        login.SubmitCode(code);
        CodeEntry.Text = string.Empty;
        CodeStep.IsVisible = false;
        SetStatus("Verifying your code…");

        var completed = await Task.WhenAny(loginTask, login.PasswordPromptRequested);
        if (completed == loginTask)
        {
            await CompleteLoginAsync(loginTask);
            return;
        }

        PasswordStep.IsVisible = true;
        SetStatus("Telegram requires your 2-step verification password.");
    }

    private async void OnSubmitPasswordClicked(object? sender, EventArgs e)
    {
        var login = RequireLogin();
        var loginTask = _telegram.LoginTask;
        if (login is null || loginTask is null) return;

        login.SubmitPassword(PasswordEntry.Text ?? string.Empty);
        PasswordEntry.Text = string.Empty;
        PasswordStep.IsVisible = false;
        SetStatus("Finishing sign in…");
        await CompleteLoginAsync(loginTask);
    }

    private async Task CompleteLoginAsync(Task<WTelegram.Client> loginTask)
    {
        try
        {
            await loginTask;
            PhoneStep.IsVisible = false;
            CodeStep.IsVisible = false;
            PasswordStep.IsVisible = false;
            CancelLoginButton.IsVisible = false;
            ShowDashboard();
            await RefreshChatsAsync();
        }
        catch (OperationCanceledException)
        {
            _telegram.CancelLogin();
            PhoneStep.IsVisible = false;
            CodeStep.IsVisible = false;
            PasswordStep.IsVisible = false;
            CancelLoginButton.IsVisible = false;
            CredentialsPanel.IsVisible = true;
            ConnectButton.IsVisible = true;
            SetStatus("Sign in cancelled.");
        }
        catch (Exception ex)
        {
            _telegram.CancelLogin();
            PhoneStep.IsVisible = false;
            CodeStep.IsVisible = false;
            PasswordStep.IsVisible = false;
            CancelLoginButton.IsVisible = false;
            CredentialsPanel.IsVisible = true;
            ConnectButton.IsVisible = true;
            SetStatus($"Sign in failed: {ex.Message}", true);
        }
    }

    private async void OnCancelLoginClicked(object? sender, EventArgs e)
    {
        var loginTask = _telegram.LoginTask;
        _telegram.CancelLogin();
        if (loginTask is not null)
        {
            try
            {
                await loginTask;
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                SetStatus($"Sign in stopped: {ex.Message}", true);
                return;
            }
        }

        PhoneStep.IsVisible = false;
        CodeStep.IsVisible = false;
        PasswordStep.IsVisible = false;
        CancelLoginButton.IsVisible = false;
        CredentialsPanel.IsVisible = true;
        ConnectButton.IsVisible = true;
        SetStatus("Sign in cancelled.");
    }

    private async void OnRefreshChatsClicked(object? sender, EventArgs e) => await RefreshChatsAsync();

    private async Task RefreshChatsAsync()
    {
        try
        {
            SetStatus("Loading your chats…");
            _chats.Clear();
            _chats.AddRange(await _telegram.ListChatsAsync());
            RenderChats();
            SetStatus($"Ready · {_chats.Count} chats available.");
        }
        catch (Exception ex)
        {
            SetStatus($"Couldn't load chats: {ex.Message}", true);
        }
    }

    private void OnChatFilterChanged(object? sender, TextChangedEventArgs e) => RenderChats();

    private void RenderChats()
    {
        ChatsList.Children.Clear();
        var filter = ChatFilterEntry.Text?.Trim();
        var visibleChats = _chats
            .Where(chat => string.IsNullOrWhiteSpace(filter) || (chat.Title ?? "").Contains(filter, StringComparison.OrdinalIgnoreCase))
            .Take(150);

        foreach (var chat in visibleChats)
        {
            var title = string.IsNullOrWhiteSpace(chat.Title) ? "Untitled chat" : chat.Title;
            var button = new Button
            {
                Text = $"{title}\n{chat.Kind}",
                BackgroundColor = Color.FromArgb("#F6F8FC"),
                TextColor = Color.FromArgb("#172033"),
                CornerRadius = 14,
                Padding = new Thickness(14, 10),
                FontSize = 14
            };
            button.Clicked += async (_, _) => await OpenChatAsync(chat);
            ChatsList.Children.Add(button);
        }

        if (ChatsList.Children.Count == 0)
            ChatsList.Children.Add(new Label { Text = "No matching chats.", TextColor = Color.FromArgb("#667085") });
    }

    private async Task OpenChatAsync(TelegramService.ChatInfo chat)
    {
        _selectedChat = chat;
        SelectedChatLabel.Text = chat.Title ?? chat.Kind;
        SearchEntry.Text = string.Empty;
        await LoadChatMediaAsync();
    }

    private async void OnSearchClicked(object? sender, EventArgs e) => await LoadChatMediaAsync();

    private async Task LoadChatMediaAsync()
    {
        if (_selectedChat is null)
        {
            SetStatus("Choose a chat first.", true);
            return;
        }

        try
        {
            SetStatus(string.IsNullOrWhiteSpace(SearchEntry.Text) ? "Loading recent media…" : "Searching messages…");
            var items = await _telegram.GetChatMediaAsync(_selectedChat, SearchEntry.Text);
            SetMediaChoices(items, _chatMedia, MediaItemsList, DownloadButton);
            SetStatus($"Found {items.Count} media item(s).");
        }
        catch (Exception ex)
        {
            SetStatus($"Couldn't load media: {ex.Message}", true);
        }
    }

    private void OnChatsTabClicked(object? sender, EventArgs e) => ShowTab(ChatsPanel);
    private void OnStoriesTabClicked(object? sender, EventArgs e) => ShowTab(StoriesPanel);
    private void OnLinksTabClicked(object? sender, EventArgs e) => ShowTab(LinksPanel);

    private void ShowTab(VisualElement panel)
    {
        ChatsPanel.IsVisible = panel == ChatsPanel;
        StoriesPanel.IsVisible = panel == StoriesPanel;
        LinksPanel.IsVisible = panel == LinksPanel;
        SetTabStyle(ChatsTabButton, panel == ChatsPanel);
        SetTabStyle(StoriesTabButton, panel == StoriesPanel);
        SetTabStyle(LinksTabButton, panel == LinksPanel);
    }

    private static void SetTabStyle(Button button, bool isSelected)
    {
        button.BackgroundColor = Color.FromArgb(isSelected ? "#3978F6" : "#FFFFFF");
        button.TextColor = Color.FromArgb(isSelected ? "#FFFFFF" : "#172033");
    }

    private async void OnActiveStoriesClicked(object? sender, EventArgs e) => await LoadStoriesAsync(pinned: false);
    private async void OnPinnedStoriesClicked(object? sender, EventArgs e) => await LoadStoriesAsync(pinned: true);

    private async Task LoadStoriesAsync(bool pinned)
    {
        var peer = StoryPeerEntry.Text?.Trim();
        if (string.IsNullOrWhiteSpace(peer))
        {
            SetStatus("Enter a username or chat ID first.", true);
            return;
        }

        try
        {
            SetStatus(pinned ? "Loading pinned stories…" : "Loading active stories…");
            var items = await _telegram.GetStoriesAsync(peer, pinned);
            SetMediaChoices(items, _storyMedia, StoryItemsList, StoryDownloadButton);
            SetStatus($"Found {items.Count} story item(s).");
        }
        catch (Exception ex)
        {
            SetStatus($"Couldn't load stories: {ex.Message}", true);
        }
    }

    private async void OnResolveLinkClicked(object? sender, EventArgs e)
    {
        var link = MessageLinkEntry.Text?.Trim();
        if (string.IsNullOrWhiteSpace(link))
        {
            SetStatus("Paste a Telegram message link first.", true);
            return;
        }

        try
        {
            SetStatus("Looking up the message…");
            _linkMedia = await _telegram.ResolveMessageLinkAsync(link);
            MessageLinkEntry.Text = string.Empty;
            LinkItemsList.Children.Clear();
            LinkItemsList.Children.Add(CreateMediaRow(_linkMedia, null));
            LinkDownloadButton.IsVisible = true;
            SetStatus("Media is ready to download.");
        }
        catch (Exception ex)
        {
            _linkMedia = null;
            LinkItemsList.Children.Clear();
            LinkDownloadButton.IsVisible = false;
            SetStatus($"Couldn't find media: {ex.Message}", true);
        }
    }

    private async void OnDownloadClicked(object? sender, EventArgs e) =>
        await DownloadSelectedAsync(_chatMedia.Where(choice => choice.IsSelected).Select(choice => choice.Item).ToList());

    private async void OnStoryDownloadClicked(object? sender, EventArgs e) =>
        await DownloadSelectedAsync(_storyMedia.Where(choice => choice.IsSelected).Select(choice => choice.Item).ToList());

    private async void OnLinkDownloadClicked(object? sender, EventArgs e)
    {
        if (_linkMedia is not null)
            await DownloadSelectedAsync([_linkMedia]);
    }

    private async Task DownloadSelectedAsync(IReadOnlyList<MediaItem> items)
    {
        if (items.Count == 0)
        {
            SetStatus("Select at least one item to download.", true);
            return;
        }

        var paths = new List<string>();
        try
        {
            for (var index = 0; index < items.Count; index++)
            {
                SetStatus($"Downloading {index + 1} of {items.Count}: {items[index].DisplayName}");
                paths.Add(await _telegram.DownloadAsync(items[index]));
            }

            _lastDownloadPath = paths[^1];
            ShareButton.IsVisible = true;
            SetStatus($"Downloaded {paths.Count} item(s). Tap Share to save or send the latest file.");
        }
        catch (Exception ex)
        {
            SetStatus($"Download failed: {ex.Message}", true);
        }
    }

    private async void OnShareClicked(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_lastDownloadPath) || !File.Exists(_lastDownloadPath))
        {
            SetStatus("The latest downloaded file is no longer available.", true);
            return;
        }

        try
        {
            await Share.Default.RequestAsync(new ShareFileRequest(
                "Share or save Telegram media",
                new ShareFile(_lastDownloadPath)));
        }
        catch (Exception ex)
        {
            SetStatus($"Couldn't open sharing: {ex.Message}", true);
        }
    }

    private void SetMediaChoices(
        IReadOnlyList<MediaItem> items,
        List<MediaChoice> choices,
        Layout layout,
        Button downloadButton)
    {
        choices.Clear();
        layout.Children.Clear();
        foreach (var item in items)
        {
            var choice = new MediaChoice(item);
            choices.Add(choice);
            layout.Children.Add(CreateMediaRow(item, choice));
        }

        if (items.Count == 0)
            layout.Children.Add(new Label { Text = "No downloadable media found.", TextColor = Color.FromArgb("#667085") });
        downloadButton.IsVisible = items.Count > 0;
    }

    private static View CreateMediaRow(MediaItem item, MediaChoice? choice)
    {
        var details = new VerticalStackLayout
        {
            Spacing = 2,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Label { Text = item.DisplayName, FontAttributes = FontAttributes.Bold, FontSize = 14, TextColor = Color.FromArgb("#172033"), LineBreakMode = LineBreakMode.TailTruncation },
                new Label { Text = $"{item.Kind} · {FormatSize(item.Size)}", FontSize = 12, TextColor = Color.FromArgb("#667085") }
            }
        };

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitionCollection { new(GridLength.Auto), new(GridLength.Star) }, ColumnSpacing = 8 };
        if (choice is not null)
        {
            var checkBox = new CheckBox { IsChecked = choice.IsSelected, VerticalOptions = LayoutOptions.Center, Color = Color.FromArgb("#3978F6") };
            checkBox.CheckedChanged += (_, args) => choice.IsSelected = args.Value;
            grid.Add(checkBox, 0);
        }
        grid.Add(details, choice is null ? 0 : 1);

        return new Border
        {
            Content = grid,
            Padding = new Thickness(10, 8),
            BackgroundColor = Color.FromArgb("#F6F8FC"),
            StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 }
        };
    }

    private static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024d:0.#} KB",
        _ => $"{bytes / (1024d * 1024):0.#} MB"
    };

    private LoginSession? RequireLogin()
    {
        var login = _telegram.CurrentLogin;
        if (login is null) SetStatus("Start sign in before submitting this step.", true);
        return login;
    }

    private void ShowDashboard()
    {
        LoginCard.IsVisible = false;
        Dashboard.IsVisible = true;
        SetStatus("Connected to Telegram.");
    }

    private void SetStatus(string message, bool isError = false)
    {
        StatusLabel.Text = message;
        StatusLabel.TextColor = Color.FromArgb(isError ? "#B42318" : "#667085");
    }

    private sealed class MediaChoice(MediaItem item)
    {
        public MediaItem Item { get; } = item;
        public bool IsSelected { get; set; }
    }
}
