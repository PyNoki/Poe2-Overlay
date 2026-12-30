using System;
using System.Globalization;

public sealed class TradeChatSettings
{
    internal const string ChannelToken = "{channel}";

    public string CommandTemplate { get; set; }
    public int FirstChannel { get; set; }
    public int LastChannel { get; set; }
    public string Listing { get; set; }
    public string ClientLogPath { get; set; }
    public bool UseSpaceInGame { get; set; }
    public bool WhisperAlertsEnabled { get; set; }
    public bool WhisperBackgroundOnly { get; set; }

    public TradeChatSettings()
    {
        CommandTemplate = "/trade " + ChannelToken;
        FirstChannel = 1;
        LastChannel = 20;
        Listing = "";
        ClientLogPath = "";
        UseSpaceInGame = true;
    }

    internal bool TryValidate(out string error)
    {
        error = null;
        if (FirstChannel < 1 || LastChannel < FirstChannel)
            error = "Enter a positive channel range with the last channel at or above the first.";
        else if (!ValidCommandTemplate(CommandTemplate))
            error = "Enter a single-line slash command with one {channel} placeholder.";
        else if (!IsSingleLine(Listing) || Listing.TrimStart().StartsWith("/", StringComparison.Ordinal))
            error = "Enter a single-line sale message that doesn't start with a slash.";
        return error == null;
    }

    private static bool ValidCommandTemplate(string template)
    {
        if (!IsSingleLine(template) || !template.TrimStart().StartsWith("/", StringComparison.Ordinal))
            return false;
        int firstToken = template.IndexOf(ChannelToken, StringComparison.Ordinal);
        return firstToken >= 0 && template.IndexOf(ChannelToken,
            firstToken + ChannelToken.Length, StringComparison.Ordinal) == -1;
    }

    internal static bool IsSingleLine(string text)
    {
        if (String.IsNullOrWhiteSpace(text))
            return false;
        foreach (char character in text)
        {
            if (Char.IsControl(character) || character == '\u2028' || character == '\u2029')
                return false;
        }
        return true;
    }
}

internal enum TradeChatPhase
{
    ReadyToJoin,
    ReadyToList
}

internal sealed class TradeChatRotation
{
    private readonly string template;

    public int FirstChannel { get; private set; }
    public int CurrentChannel { get; private set; }
    public int LastChannel { get; private set; }
    public string Listing { get; private set; }
    public TradeChatPhase Phase { get; private set; }

    public TradeChatRotation(TradeChatSettings settings)
    {
        if (settings == null)
            throw new ArgumentNullException("settings");
        string error;
        if (!settings.TryValidate(out error))
            throw new ArgumentException(error, "settings");

        template = settings.CommandTemplate.Trim();
        FirstChannel = settings.FirstChannel;
        CurrentChannel = FirstChannel;
        LastChannel = settings.LastChannel;
        string listing = settings.Listing.Trim();
        Listing = listing.StartsWith("$", StringComparison.Ordinal) ? listing : "$" + listing;
        Phase = TradeChatPhase.ReadyToJoin;
    }

    public string CurrentLine
    {
        get
        {
            if (Phase == TradeChatPhase.ReadyToList)
                return Listing;
            return template.Replace(TradeChatSettings.ChannelToken,
                CurrentChannel.ToString(CultureInfo.InvariantCulture));
        }
    }

    public void RetryJoin()
    {
        Phase = TradeChatPhase.ReadyToJoin;
    }

    public void MarkSubmitted()
    {
        if (Phase == TradeChatPhase.ReadyToJoin)
            Phase = TradeChatPhase.ReadyToList;
        else
            Advance();
    }

    public void Skip()
    {
        Advance();
    }

    private void Advance()
    {
        CurrentChannel = CurrentChannel == LastChannel ? FirstChannel : CurrentChannel + 1;
        Phase = TradeChatPhase.ReadyToJoin;
    }
}
