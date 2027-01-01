using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class TradeChatPanel : UserControl
{
    private static readonly Color Surface = DeskTheme.Surface;
    private static readonly Color Inset = DeskTheme.Canvas;
    private static readonly Color TextColor = DeskTheme.Ink;
    private static readonly Color Muted = DeskTheme.Muted;
    private static readonly Color Accent = DeskTheme.Mint;
    private readonly ShopSettings settings;
    private readonly Func<bool> saveSettings;
    private readonly TextBox listing = new TextBox();
    private readonly TextBox template = new TextBox();
    private readonly NumericUpDown first = ChannelPicker("First trade channel");
    private readonly NumericUpDown last = ChannelPicker("Last trade channel");
    private readonly CheckBox spaceInGame = new DeskCheck();
    private readonly CheckBox whisperSound = new DeskCheck();
    private readonly CheckBox whisperBackground = new DeskCheck();
    private readonly Label whisperHint = MakeLabel("", Muted);
    private readonly Button testChime;
    private readonly Label channel;
    private readonly Label status;
    private readonly Label help;
    private readonly Button start;
    private readonly Button pause;
    private readonly Button stop;
    private readonly Button retry;
    private readonly Button skip;
    private readonly Control[] setup;
    private TradeChatRotation rotation;
    private bool draftReady;
    private bool submitting;
    private bool interrupted;
    private bool restoringSettings;

    public bool IsActive { get { return rotation != null; } }
    public bool IsPaused { get; private set; }
    public bool UseSpaceInGame { get { return spaceInGame.Checked; } }
    public bool IsSubmitting { get { return submitting; } }
    public event Action WhisperSettingsChanged;
    public event Action TestWhisperSound;
    public event Action HotkeysRequested;
    public event Action RotationChanged;

    public TradeChatPanel(ShopSettings settings, Func<bool> saveSettings)
    {
        this.settings = settings;
        this.saveSettings = saveSettings;
        Dock = DockStyle.Fill;
        BackColor = Surface;
        ForeColor = TextColor;
        AutoScroll = true;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Top, ColumnCount = 1, AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(16, 12, 16, 10)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Controls.Add(layout);

        var heading = MakeLabel("Sale message", TextColor);
        heading.Font = new Font("Segoe UI Semibold", 14);
        layout.Controls.Add(heading);
        ConfigureField(listing, "Sale message");
        var messageBox = WrapField(listing, 41);
        messageBox.Dock = DockStyle.Top;
        layout.Controls.Add(messageBox);

        var range = MakeRow();
        range.Controls.Add(MakeLabel("Join command", TextColor));
        ConfigureField(template, "Join command template");
        var command = WrapField(template, 31);
        command.Width = 189;
        range.Controls.Add(command);
        range.Controls.Add(MakeLabel("First channel", TextColor));
        range.Controls.Add(first);
        range.Controls.Add(MakeLabel("Last channel", TextColor));
        range.Controls.Add(last);
        layout.Controls.Add(range);
        layout.Controls.Add(MakeLabel("Use {channel} for the channel number in the join command.", Muted));

        var actions = MakeRow();
        start = MakeButton("Start rotation", Start);
        pause = MakeButton("Pause", delegate { TogglePause(); });
        stop = MakeButton("Stop", Stop);
        ((DeskButton)start).Primary = true;
        start.Name = "SellerStart";
        pause.Name = "SellerPause";
        stop.Name = "SellerStop";
        retry = MakeButton("Retry join", delegate { RetryJoin(); });
        skip = MakeButton("Skip channel", delegate { Skip(); });
        retry.Name = "SellerRetry";
        skip.Name = "SellerSkip";
        actions.Controls.AddRange(new Control[] { start, pause, stop, retry, skip });
        layout.Controls.Add(actions);

        var preferences = MakeRow();
        spaceInGame.Name = "SellerEnabled";
        ConfigureCheckbox(spaceInGame, "");
        var keys = new LinkLabel
        {
            Name = "SellerHotkeys", Text = "Change hotkeys", AutoSize = true,
            LinkColor = DeskTheme.Accent, ActiveLinkColor = TextColor, Margin = new Padding(0, 8, 18, 2)
        };
        keys.LinkClicked += delegate { if (HotkeysRequested != null) HotkeysRequested(); };
        preferences.Controls.AddRange(new Control[] { spaceInGame, keys });
        layout.Controls.Add(preferences);

        var alerts = MakeRow();
        whisperSound.Name = "SellerWhisperSound";
        whisperBackground.Name = "SellerWhisperBackground";
        ConfigureCheckbox(whisperSound, "Extra whisper sound");
        ConfigureCheckbox(whisperBackground, "Only when PoE2 is in the background");
        testChime = MakeButton("Test chime", delegate
        {
            if (whisperSound.Checked && TestWhisperSound != null) TestWhisperSound();
        });
        testChime.Name = "SellerTestChime";
        alerts.Controls.AddRange(new Control[] { whisperSound, whisperBackground, testChime });
        layout.Controls.Add(alerts);
        whisperHint.Name = "SellerWhisperHint";
        layout.Controls.Add(whisperHint);

        channel = MakeLabel("", Accent);
        channel.Font = new Font(Font.FontFamily, 13F, FontStyle.Bold);
        layout.Controls.Add(channel);
        help = MakeLabel("", Muted);
        help.Name = "SellerHelp";
        layout.Controls.Add(help);
        status = MakeLabel("", TextColor);
        status.Name = "SellerStatus";
        layout.Controls.Add(status);
        Resize += delegate
        {
            var available = new Size(Math.Max(100, ClientSize.Width - 44), 0);
            help.MaximumSize = available;
            status.MaximumSize = available;
            whisperHint.MaximumSize = available;
        };

        setup = new Control[] { listing, template, first, last };
        TradeChatSettings saved = settings.ChatSeller ?? new TradeChatSettings();
        listing.Text = saved.Listing ?? "";
        template.Text = saved.CommandTemplate ?? "";
        first.Value = Math.Max(1, saved.FirstChannel);
        last.Value = Math.Max(1, saved.LastChannel);
        spaceInGame.Checked = saved.UseSpaceInGame;
        whisperSound.Checked = saved.WhisperAlertsEnabled;
        whisperBackground.Checked = saved.WhisperBackgroundOnly;
        RefreshWhisperControls();
        spaceInGame.CheckedChanged += delegate { SavePreferences(); };
        whisperSound.CheckedChanged += delegate { SavePreferences(); };
        whisperBackground.CheckedChanged += delegate { SavePreferences(); };
        RefreshHotkey();
        ShowStatus("Set your listing and channel range, then start the rotation.");
    }

    internal void ToggleWhisperSound()
    {
        whisperSound.Checked = !whisperSound.Checked;
    }

    private void RefreshWhisperControls()
    {
        whisperBackground.Enabled = testChime.Enabled = whisperSound.Checked;
        ShowWhisperLogStatus(true);
    }

    internal void ShowWhisperLogStatus(bool hasLog)
    {
        whisperHint.Text = !whisperSound.Checked ?
            "Game sounds only. If whispers are silent, check Chat Alerts Volume and Mute in Background in PoE2’s Sound options." :
            !hasLog ? "Waiting for Client.txt. Start PoE2 and bring it into focus to find the log." :
            whisperBackground.Checked ?
            "The overlay reads Client.txt and chimes only while you’re away. PoE2 controls its own whisper sound." :
            "The overlay reads Client.txt and adds a Windows chime to incoming whispers. PoE2’s own sound stays unchanged.";
    }

    public void RefreshHotkey()
    {
        spaceInGame.Text = "Use " + settings.SellerKey + " in PoE2";
        RefreshHelp();
        if (!IsActive) return;
        if (!IsPaused && (draftReady || submitting)) ClearPreparedLine();
        else ShowStatus(PasteHint());
    }

    private void RefreshHelp()
    {
        help.Text = IsPaused ?
            settings.SellerKey + " is available in game. " + (UseSpaceInGame ?
                "After you resume, the next press pastes a fresh draft." : "The paste and send shortcut is off.") :
            "With chat closed, press " + settings.SellerKey + " to open chat and paste. " +
            "Check the draft, then press " + settings.SellerKey + " again to send. " +
            "Press " + settings.SellerPauseKey + " to pause or resume.";
    }

    private string PasteHint()
    {
        if (IsPaused)
            return "Paused on trade " + rotation.CurrentChannel + ". Close any open draft with Esc. " +
                "Press " + settings.SellerPauseKey + " to resume.";
        return UseSpaceInGame ? "Focus PoE2 with chat closed. " + settings.SellerKey + " pastes " + rotation.CurrentLine + "." :
            "The shortcut is off. Check “" + spaceInGame.Text + "” to continue.";
    }

    private void SavePreferences()
    {
        if (restoringSettings)
            return;
        TradeChatSettings saved = settings.ChatSeller ?? new TradeChatSettings();
        bool previousSpace = saved.UseSpaceInGame;
        bool previousSound = saved.WhisperAlertsEnabled;
        bool previousBackground = saved.WhisperBackgroundOnly;
        saved.UseSpaceInGame = UseSpaceInGame;
        saved.WhisperAlertsEnabled = whisperSound.Checked;
        saved.WhisperBackgroundOnly = whisperBackground.Checked;
        settings.ChatSeller = saved;
        if (saveSettings())
        {
            if (previousSound != saved.WhisperAlertsEnabled || previousBackground != saved.WhisperBackgroundOnly)
            {
                RefreshWhisperControls();
                if (WhisperSettingsChanged != null) WhisperSettingsChanged();
            }
            if (previousSpace != saved.UseSpaceInGame)
            {
                DebugLog.Write("Seller", UseSpaceInGame ? "Chat shortcut enabled." : "Chat shortcut disabled.");
                RefreshHotkey();
                if (RotationChanged != null) RotationChanged();
            }
            return;
        }
        saved.UseSpaceInGame = previousSpace;
        saved.WhisperAlertsEnabled = previousSound;
        saved.WhisperBackgroundOnly = previousBackground;
        restoringSettings = true;
        spaceInGame.Checked = previousSpace;
        whisperSound.Checked = previousSound;
        whisperBackground.Checked = previousBackground;
        restoringSettings = false;
        ShowStatus("Poe2 Overlay could not save that setting.");
    }

    private void Start()
    {
        if (IsActive || submitting)
            return;
        TradeChatSettings previous = settings.ChatSeller;
        var proposed = new TradeChatSettings
        {
            CommandTemplate = template.Text, Listing = listing.Text,
            FirstChannel = (int)first.Value, LastChannel = (int)last.Value,
            UseSpaceInGame = UseSpaceInGame, WhisperAlertsEnabled = whisperSound.Checked,
            WhisperBackgroundOnly = whisperBackground.Checked,
            ClientLogPath = previous == null ? "" : previous.ClientLogPath
        };
        string error;
        if (!proposed.TryValidate(out error))
        {
            ShowStatus(error);
            return;
        }
        settings.ChatSeller = proposed;
        if (!saveSettings())
        {
            settings.ChatSeller = previous;
            ShowStatus("Poe2 Overlay could not save the rotation.");
            return;
        }
        rotation = new TradeChatRotation(proposed);
        draftReady = false;
        DebugLog.Write("Seller", UseSpaceInGame ? "Rotation started. Waiting for PoE2 focus." :
            "Rotation started with the chat shortcut disabled.");
        ShowStatus(PasteHint());
        if (RotationChanged != null) RotationChanged();
    }

    public string TogglePause()
    {
        if (!IsActive)
            return ShowStatus("Start a rotation in Chat Seller.");

        IsPaused = !IsPaused;
        RefreshHelp();
        if (IsPaused)
        {
            // Keep the channel and phase, but never let a late paste or
            // Enter survive a quick pause followed immediately by a resume.
            draftReady = false;
            interrupted = submitting;
        }
        DebugLog.Write("Seller", IsPaused ? "Rotation paused. Confirmation cleared." : "Rotation resumed.");
        string message = ShowStatus(IsPaused ? PasteHint() :
            "Resumed on trade " + rotation.CurrentChannel + ". " +
            (UseSpaceInGame ? "Close any open chat with Esc, then press " + settings.SellerKey + " to paste." : PasteHint()));
        if (RotationChanged != null) RotationChanged();
        return message;
    }

    public async Task<string> GameNextStep(Func<string, Task<string>> pasteDraft, Func<Task<string>> pressEnter)
    {
        if (IsPaused)
            return ShowStatus(PasteHint());
        if (submitting)
            return ShowStatus("Finish the current key press before continuing.");
        if (!IsActive)
            return ShowStatus("Start a rotation in Chat Seller.");
        if (!UseSpaceInGame)
            return ShowStatus(PasteHint());

        TradeChatRotation activeRotation = rotation;
        bool sendingDraft = draftReady;
        string line = activeRotation.CurrentLine;
        submitting = true;
        interrupted = false;
        DebugLog.Write("Seller", sendingDraft ? "Requesting Enter for the prepared draft." : "Opening chat to paste a draft.");
        ShowStatus(sendingDraft ? "Pressing Enter in PoE2…" : "Pasting into PoE2 chat…");
        string error;
        try
        {
            error = sendingDraft ? await pressEnter() : await pasteDraft(line);
        }
        finally
        {
            submitting = false;
        }

        if (IsDisposed || Disposing)
            return "";
        if (rotation != activeRotation)
            return ShowStatus("Rotation stopped.");
        if (IsPaused)
            return ShowStatus(PasteHint());
        // A pause or target change invalidates even a successful late completion.
        if (interrupted)
            return ShowStatus("Chat step interrupted. Close any open draft with Esc. " + PasteHint());
        if (error != null)
        {
            draftReady = false;
            DebugLog.Write("Seller", sendingDraft ? "Enter failed. Check focus and close any draft." :
                "Pasting failed. Check focus, clipboard access and the chat window.");
            return ShowStatus(error);
        }
        if (!sendingDraft)
        {
            draftReady = true;
            DebugLog.Write("Seller", "Paste keys sent. Waiting for a separate press to send.");
            return ShowStatus("Check the draft in PoE2. " + settings.SellerKey + " sends it if it looks right.\n" + line);
        }

        draftReady = false;
        activeRotation.MarkSubmitted();
        DebugLog.Write("Seller", "Enter sent. The next press will paste a draft.");
        string next = activeRotation.Phase == TradeChatPhase.ReadyToList ? "the listing for trade " + activeRotation.CurrentChannel :
            activeRotation.CurrentLine;
        return ShowStatus("Enter pressed. " + settings.SellerKey + " pastes " + next + ".");
    }

    public string RetryJoin()
    {
        if (IsPaused)
            return ShowStatus(PasteHint());
        if (!IsActive || submitting)
            return ShowStatus("Start a rotation or finish the current key press.");
        draftReady = false;
        rotation.RetryJoin();
        return ShowStatus("Close any open chat draft. " + PasteHint());
    }

    public string Skip()
    {
        if (IsPaused)
            return ShowStatus(PasteHint());
        if (!IsActive || submitting)
            return ShowStatus("Start a rotation or finish the current key press.");
        draftReady = false;
        rotation.Skip();
        return ShowStatus("Channel skipped. Close any open chat draft. " + PasteHint());
    }

    public void ClearPreparedLine()
    {
        if (!IsActive || (!draftReady && (!submitting || interrupted)))
            return;
        draftReady = false;
        interrupted = submitting;
        DebugLog.Write("Seller", submitting ? "Chat step interrupted. Confirmation cleared." :
            "Prepared draft cleared. The next press will paste again.");
        ShowStatus("Close any open chat with Esc. " + PasteHint());
    }

    private void Stop()
    {
        draftReady = false;
        IsPaused = false;
        RefreshHelp();
        rotation = null;
        DebugLog.Write("Seller", "Rotation stopped.");
        ShowStatus("Rotation stopped.");
        if (RotationChanged != null) RotationChanged();
    }

    public string ShowStatus(string message)
    {
        if (IsDisposed || Disposing)
            return message;
        bool active = IsActive;
        foreach (Control field in setup)
            field.Enabled = !active && !submitting;
        start.Enabled = !active && !submitting;
        pause.Enabled = stop.Enabled = active;
        pause.Text = IsPaused ? "Resume" : "Pause";
        retry.Enabled = skip.Enabled = active && !IsPaused && !submitting;
        channel.Text = IsPaused ? "Paused  ·  Trade " + rotation.CurrentChannel :
            active ? "Trade " + rotation.CurrentChannel + "  ·  Loops " +
            rotation.FirstChannel + "–" + rotation.LastChannel + " until stopped" : "Rotation idle";
        status.Text = message;
        return message;
    }

    private static FlowLayoutPanel MakeRow()
    {
        return new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = new Padding(0, 4, 0, 5) };
    }

    private static void ConfigureField(TextBox field, string name)
    {
        field.AccessibleName = name;
        DeskTheme.Dark(field);
        field.BackColor = Inset;
        field.ForeColor = TextColor;
    }

    private static DeskCard WrapField(TextBox field, int height)
    {
        var frame = new DeskCard(true) { Height = height, Margin = new Padding(3, 2, 6, 4) };
        field.BorderStyle = BorderStyle.None;
        field.Dock = DockStyle.Fill;
        frame.Padding = new Padding(10, (height - field.PreferredHeight)/2, 10, 3);
        frame.Controls.Add(field);
        return frame;
    }

    private static void ConfigureCheckbox(CheckBox checkbox, string text)
    {
        checkbox.Text = text;
        checkbox.AutoSize = true;
        checkbox.ForeColor = TextColor;
        checkbox.Margin = new Padding(3, 7, 14, 2);
    }

    private static NumericUpDown ChannelPicker(string name)
    {
        return new DeskNumber { AccessibleName = name, Minimum = 1, Maximum = Int32.MaxValue, Width = 93, BackColor = Inset, ForeColor = TextColor };
    }

    private static Label MakeLabel(string text, Color color)
    {
        return new Label { Text = text, ForeColor = color, AutoSize = true, Margin = new Padding(3, 6, 8, 3), UseMnemonic = false };
    }

    private static Button MakeButton(string text, Action action)
    {
        var button = new DeskButton
        {
            Text = text, AutoSize = true, MinimumSize = new Size(0, 29), FlatStyle = FlatStyle.Flat,
            ForeColor = TextColor, BackColor = DeskTheme.Raised, Margin = new Padding(3, 2, 5, 2),
        };
        button.FlatAppearance.BorderColor = DeskTheme.Stroke;
        button.Click += delegate { action(); };
        return button;
    }
}
