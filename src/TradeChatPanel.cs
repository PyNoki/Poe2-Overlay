using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class TradeChatPanel : UserControl
{
    private static readonly Color Surface = Color.FromArgb(21, 25, 34);
    private static readonly Color Inset = Color.FromArgb(13, 16, 23);
    private static readonly Color TextColor = Color.FromArgb(234, 240, 250);
    private static readonly Color Muted = Color.FromArgb(169, 182, 202);
    private static readonly Color Accent = Color.FromArgb(135, 214, 175);
    private readonly ShopSettings settings;
    private readonly Func<bool> saveSettings;
    private readonly TextBox listing = new TextBox();
    private readonly TextBox template = new TextBox();
    private readonly NumericUpDown first = ChannelPicker("First trade channel");
    private readonly NumericUpDown last = ChannelPicker("Last trade channel");
    private readonly CheckBox spaceInGame = new CheckBox();
    private readonly CheckBox whisperSound = new CheckBox();
    private readonly Label channel;
    private readonly Label status;
    private readonly Button start;
    private readonly Button stop;
    private readonly Button retry;
    private readonly Button skip;
    private readonly Control[] setup;
    private TradeChatRotation rotation;
    private bool draftReady;
    private bool submitting;
    private bool restoringSettings;

    public bool IsActive { get { return rotation != null; } }
    public bool UseSpaceInGame { get { return spaceInGame.Checked; } }
    public bool IsSubmitting { get { return submitting; } }
    public event Action WhisperSettingsChanged;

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

        layout.Controls.Add(MakeLabel("Sale message", TextColor));
        ConfigureField(listing, "Sale message");
        listing.Dock = DockStyle.Fill;
        layout.Controls.Add(listing);

        var range = MakeRow();
        range.Controls.Add(MakeLabel("Join command", TextColor));
        ConfigureField(template, "Join command template");
        template.Width = 208;
        range.Controls.Add(template);
        range.Controls.Add(MakeLabel("First channel", TextColor));
        range.Controls.Add(first);
        range.Controls.Add(MakeLabel("Last channel", TextColor));
        range.Controls.Add(last);
        layout.Controls.Add(range);
        layout.Controls.Add(MakeLabel("Use {channel} for the channel number in the join command.", Muted));

        var actions = MakeRow();
        start = MakeButton("Start rotation", Start);
        stop = MakeButton("Stop", Stop);
        retry = MakeButton("Retry join", delegate { RetryJoin(); });
        skip = MakeButton("Skip channel", delegate { Skip(); });
        actions.Controls.AddRange(new Control[] { start, stop, retry, skip });
        layout.Controls.Add(actions);

        var preferences = MakeRow();
        ConfigureCheckbox(spaceInGame, "Use Space in PoE2");
        ConfigureCheckbox(whisperSound, "Whisper sound (reads Client.txt)");
        preferences.Controls.AddRange(new Control[] { spaceInGame, whisperSound });
        layout.Controls.Add(preferences);

        channel = MakeLabel("", Accent);
        channel.Font = new Font(Font.FontFamily, 13F, FontStyle.Bold);
        layout.Controls.Add(channel);
        var help = MakeLabel("Start with chat closed. Space opens chat and pastes the line. Check the text, then press Space again for Enter.", Muted);
        layout.Controls.Add(help);
        status = MakeLabel("", TextColor);
        layout.Controls.Add(status);
        Resize += delegate
        {
            var available = new Size(Math.Max(100, ClientSize.Width - 44), 0);
            help.MaximumSize = available;
            status.MaximumSize = available;
        };

        setup = new Control[] { listing, template, first, last };
        TradeChatSettings saved = settings.ChatSeller ?? new TradeChatSettings();
        listing.Text = saved.Listing ?? "";
        template.Text = saved.CommandTemplate ?? "";
        first.Value = Math.Max(1, saved.FirstChannel);
        last.Value = Math.Max(1, saved.LastChannel);
        spaceInGame.Checked = saved.UseSpaceInGame;
        whisperSound.Checked = saved.WhisperAlertsEnabled;
        spaceInGame.CheckedChanged += delegate { SavePreferences(); };
        whisperSound.CheckedChanged += delegate { SavePreferences(); };
        ShowStatus("Set your listing and channel range, then start the rotation.");
    }

    private void SavePreferences()
    {
        if (restoringSettings)
            return;
        TradeChatSettings saved = settings.ChatSeller ?? new TradeChatSettings();
        bool previousSpace = saved.UseSpaceInGame;
        bool previousSound = saved.WhisperAlertsEnabled;
        saved.UseSpaceInGame = UseSpaceInGame;
        saved.WhisperAlertsEnabled = whisperSound.Checked;
        settings.ChatSeller = saved;
        if (saveSettings())
        {
            if (previousSound != saved.WhisperAlertsEnabled && WhisperSettingsChanged != null)
                WhisperSettingsChanged();
            return;
        }
        saved.UseSpaceInGame = previousSpace;
        saved.WhisperAlertsEnabled = previousSound;
        restoringSettings = true;
        spaceInGame.Checked = previousSpace;
        whisperSound.Checked = previousSound;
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
        ShowStatus("Focus PoE2 with chat closed. Space pastes " + rotation.CurrentLine + ".");
    }

    public async Task<string> GameNextStep(Func<string, Task<string>> pasteDraft, Func<Task<string>> pressEnter)
    {
        if (submitting)
            return ShowStatus("Finish the current key press before continuing.");
        if (!IsActive)
            return ShowStatus("Start a rotation in Chat Seller.");

        TradeChatRotation activeRotation = rotation;
        bool sendingDraft = draftReady;
        string line = activeRotation.CurrentLine;
        submitting = true;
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
        if (error != null)
        {
            draftReady = false;
            return ShowStatus(error);
        }
        if (!sendingDraft)
        {
            draftReady = true;
            return ShowStatus("Check the draft in PoE2. Space sends it if it looks right.\n" + line);
        }

        draftReady = false;
        activeRotation.MarkSubmitted();
        string next = activeRotation.Phase == TradeChatPhase.ReadyToList ? "the listing for trade " + activeRotation.CurrentChannel :
            activeRotation.CurrentLine;
        return ShowStatus("Enter pressed. Space pastes " + next + ".");
    }

    public string RetryJoin()
    {
        if (!IsActive || submitting)
            return ShowStatus("Start a rotation or finish the current key press.");
        draftReady = false;
        rotation.RetryJoin();
        return ShowStatus("Close any open chat draft. Space pastes " + rotation.CurrentLine + " again.");
    }

    public string Skip()
    {
        if (!IsActive || submitting)
            return ShowStatus("Start a rotation or finish the current key press.");
        draftReady = false;
        rotation.Skip();
        return ShowStatus("Channel skipped. Close any open chat draft. Space pastes " + rotation.CurrentLine + ".");
    }

    public void ClearPreparedLine()
    {
        if (!draftReady || submitting)
            return;
        draftReady = false;
        ShowStatus("Switched away from PoE2. Close any open chat with Esc. Space will paste " + rotation.CurrentLine + " again.");
    }

    private void Stop()
    {
        draftReady = false;
        rotation = null;
        ShowStatus("Rotation stopped.");
    }

    public string ShowStatus(string message)
    {
        if (IsDisposed || Disposing)
            return message;
        bool active = IsActive;
        foreach (Control field in setup)
            field.Enabled = !active && !submitting;
        start.Enabled = !active && !submitting;
        stop.Enabled = active;
        retry.Enabled = skip.Enabled = active && !submitting;
        channel.Text = active ? "Trade " + rotation.CurrentChannel + "  ·  Loops " +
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
        field.BackColor = Inset;
        field.ForeColor = TextColor;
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
        return new NumericUpDown { AccessibleName = name, Minimum = 1, Maximum = Int32.MaxValue, Width = 93, BackColor = Inset, ForeColor = TextColor };
    }

    private static Label MakeLabel(string text, Color color)
    {
        return new Label { Text = text, ForeColor = color, AutoSize = true, Margin = new Padding(3, 6, 8, 3), UseMnemonic = false };
    }

    private static Button MakeButton(string text, Action action)
    {
        var button = new Button
        {
            Text = text, AutoSize = true, MinimumSize = new Size(0, 29), FlatStyle = FlatStyle.Flat,
            ForeColor = TextColor, BackColor = Color.FromArgb(38, 49, 67), Margin = new Padding(3, 2, 5, 2),
        };
        button.FlatAppearance.BorderColor = Color.FromArgb(81, 98, 124);
        button.Click += delegate { action(); };
        return button;
    }
}
