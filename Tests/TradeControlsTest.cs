using System;

internal static class TradeControlsTest
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    internal static void Run()
    {
        Check(TradeCommands.SellerOwns(true, "Ctrl+Space", "Ctrl+Space") &&
            !TradeCommands.SellerOwns(false, "Ctrl+Space", "Ctrl+Space") &&
            !TradeCommands.SellerOwns(true, "Ctrl+Space", "Ctrl+Shift+Space"), "Trade shortcut ownership");
        Check(TradeCommands.Request(true, true, false, "wait") == "disarm" &&
            TradeCommands.Request(true, false, true, "search") == "arm" &&
            TradeCommands.Request(false, true, true, "pause") == "stop" &&
            TradeCommands.Request(false, true, false, "wait") == "start" &&
            TradeCommands.Request(false, false, false, "limited") == null &&
            TradeCommands.Request(false, false, true, "limited") == "stop", "Trade request direction");
        var pending = new TradeCommands();
        pending.Sent("one", "arm", 42);
        Check(pending.Refresh("one", false, true, 500) && pending.Waiting, "Early status ended pending arm");
        Check(pending.Refresh("one", true, true, 700) && !pending.Waiting, "Tab did not confirm arm");
        pending.Sent("one", "stop", 800);
        Check(!pending.Refresh("one", false, true, 3300) && !pending.Waiting, "Unconfirmed stop did not expire");
        pending.Sent("one", "start", 3301);
        Check(pending.Refresh("two", false, false, 3302) && !pending.Waiting, "Reconnected to a different tab");
        pending.Sent("two", "disarm", 3303);
        Check(pending.Refresh(null, false, false, 3304) && !pending.Waiting, "Disconnected with a pending request");
    }
}
