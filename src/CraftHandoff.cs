using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

// One replaceable, local message for the latest dashboard. No background
// clipboard reads, server, or browser navigation are needed after launch.
internal sealed class CraftHandoff
{
    internal const string FileName = "MasterCrafter.Roll.html";
    private readonly string path;
    private int sequence;
    internal string Session { get; private set; }

    internal CraftHandoff(string directory)
    {
        path = Path.Combine(directory, FileName);
        Session = Guid.NewGuid().ToString("N");
        if (!Write(null, false)) Session = null;
    }

    internal bool Post(string text)
    {
        if (Session == null || String.IsNullOrWhiteSpace(text) || text.Length > 65536) return false;
        return Write(text, false);
    }

    internal void Close()
    {
        if (Session == null) return;
        Write(null, true);
        Session = null;
    }

    private bool Write(string text, bool closed)
    {
        var message = new { session = Session, id = ++sequence, closed = closed, text = text,
            at = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) };
        string data = new JavaScriptSerializer().Serialize(message).Replace("<", "\\u003c");
        // file:// parents have opaque origins. Release data only to the
        // launch-specific frame. An older planner receives only a stop signal.
        const string page = "<!doctype html><meta charset=utf-8>" +
            "<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; script-src 'unsafe-inline'; base-uri 'none'; form-action 'none'\">" +
            "<script type=application/json id=roll>";
        const string relay = "</script><script>if(parent!==window){" +
            "const session=location.hash.slice(1),m=JSON.parse(document.getElementById('roll').textContent);" +
            "parent.postMessage(m.session===session?m:{session,closed:true},'*');}</script>";
        // Always truncate the last paste, including on reset and exit.
        // A concurrent browser read can miss this update and retry on focus.
        try
        {
            File.WriteAllText(path, page + data + relay, new UTF8Encoding(false));
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }
}
