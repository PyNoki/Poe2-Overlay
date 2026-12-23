using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

// Interactive x64 test. Only the local text box may receive test input.
// Compile with .\Build.ps1 -SellerKeyboardTest.
internal sealed class SellerKeyboardTest : Form
{
    private const int SpaceId = 8;
    private const string Listing = "WTS White Heavy Belts 34 = 3 Div";
    private readonly DeskWindow desk;
    private readonly TextBox chat = new TextBox { Dock = DockStyle.Top, ReadOnly = true };
    private readonly Button run = new Button { Dock = DockStyle.Top, Text = "Test Space in this window (replaces clipboard contents)" };
    private readonly Label report = new Label { Dock = DockStyle.Fill };
    private bool armed;
    private bool expectSpace;
    private int shortcuts;
    private int enters;
    private int pastes;
    private string submitted;
    private readonly Stopwatch timing = new Stopwatch();
    private string expectedDraft;
    private long receivedMs;
    private long readyMs;
    private Task<string> step;
    private int result = 1;

    [STAThread]
    private static int Main()
    {
        var settings = ShopSettings.CreateDefault();
        settings.ChatSeller.FirstChannel = 2;
        settings.ChatSeller.LastChannel = 3;
        settings.ChatSeller.Listing = Listing;
        using (var window = new DeskWindow(settings, () => true))
        using (var test = new SellerKeyboardTest(window))
        {
            Application.Run(test);
            return test.result;
        }
    }

    private SellerKeyboardTest(DeskWindow window)
    {
        desk = window;
        Text = "Local Poe2 Overlay keyboard test";
        Width = 640;
        Height = 300;
        StartPosition = FormStartPosition.CenterScreen;
        Controls.Add(report);
        Controls.Add(chat);
        Controls.Add(run);
        chat.TextChanged += delegate
        {
            if (timing.IsRunning && chat.Text == expectedDraft)
                receivedMs = timing.ElapsedMilliseconds;
        };
        chat.KeyDown += delegate(object sender, KeyEventArgs e)
        {
            if (!LocalFocus())
                return;
            if (e.KeyData == (Keys.Control | Keys.V))
                pastes++;
            if (e.KeyCode != Keys.Enter)
                return;
            e.SuppressKeyPress = true;
            enters++;
            if (!chat.ReadOnly)
            {
                receivedMs = timing.ElapsedMilliseconds;
                submitted = chat.Text;
            }
            chat.ReadOnly = !chat.ReadOnly;
            chat.Text = chat.ReadOnly ? "" : "$";
            chat.Select(chat.TextLength, 0);
        };
        Deactivate += delegate { armed = false; };
        chat.LostFocus += delegate { armed = false; };
        desk.ShortcutPressed += delegate(int id, Keys key, int time)
        {
            ++shortcuts;
            if (id != SpaceId || !expectSpace || !LocalFocus())
            {
                armed = false;
                return;
            }
            expectSpace = false;
            step = RunStep();
        };
        run.Click += RunTest;
    }

    private async Task<string> RunStep()
    {
        string status = await desk.Seller.GameNextStep(
            line => SellerChatSubmit.PasteDraftAsync(line, LocalFocus),
            () => SellerChatSubmit.PressEnterAsync(LocalFocus));
        readyMs = timing.ElapsedMilliseconds;
        return status;
    }

    private bool LocalFocus()
    {
        return armed && chat.Focused && GetForegroundWindow() == Handle;
    }

    private async void RunTest(object sender, EventArgs args)
    {
        bool registered = false;
        try
        {
            run.Enabled = false;
            typeof(TradeChatPanel).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(desk.Seller, null);
            Require(desk.Seller.IsActive, "Rotation could not start.");
            chat.Focus();
            await Task.Delay(150);
            armed = true;
            Require(LocalFocus(), "Test window does not have keyboard focus.");
            registered = desk.AddShortcut(SpaceId, Keys.Space, 0);
            Require(registered, "Space hotkey unavailable.");

            // The last submission must leave the next press ready to join the
            // configured first channel, without an extra paste or Enter.
            string[] lines = { "/trade 2", "$" + Listing, "/trade 3", "$" + Listing, "/trade 2" };
            for (int n = 1; n < 2 * lines.Length; n++)
            {
                string expected = lines[(n - 1) / 2];
                expectedDraft = (n & 1) != 0 ? expected : null;
                string status = await PressSpace();
                Require(shortcuts == n && enters == n, "Unexpected hotkey or Enter count. " + status);
                Require(pastes == (n + 1) / 2, "Expected one Ctrl+V per draft and none on submission. " + status);
                if ((n & 1) != 0)
                    Require(!chat.ReadOnly && chat.Text == expected,
                        "Draft mismatch. Expected [" + expected + "], got [" + chat.Text + "]. " + status);
                else
                    Require(chat.ReadOnly && submitted == expected, "Submission mismatch. " + status);
                Require(receivedMs >= 0 && readyMs >= 0, "Missing input timing.");
                report.Text += String.Format("Space {0}    Received {1} ms    Ready {2} ms    {3} [{4}]\r\n",
                    n, receivedMs, readyMs, chat.ReadOnly ? "submitted" : "drafted", expected);
            }
            result = 0;
            report.Text += "PASS    5 drafts, 5 Ctrl+V presses, 4 submissions, returned to trade 2";
        }
        catch (Exception error)
        {
            report.Text += "FAILED " + error.GetBaseException().Message;
        }
        finally
        {
            armed = false;
            if (registered)
                desk.RemoveShortcut(SpaceId);
        }
    }

    private async Task<string> PressSpace()
    {
        step = null;
        expectSpace = true;
        var space = new[] { new Input { Type = 1, Scan = 0x39, Flags = 8 },
                            new Input { Type = 1, Scan = 0x39, Flags = 10 } };
        Require(LocalFocus() && ModifierKeys == Keys.None, "Lost test focus or a modifier is down.");
        receivedMs = readyMs = -1;
        timing.Restart();
        uint sent = SendInput(2, space, 40);
        if (sent == 1 && LocalFocus())
            SendInput(1, new[] { space[1] }, 40);
        Require(sent == 2, "Windows did not accept Space.");
        for (int i = 0; i < 50 && step == null && LocalFocus(); i++)
            await Task.Delay(15);
        Require(step != null, "Space did not reach the registered hotkey.");
        if (await Task.WhenAny(step, Task.Delay(6000)) != step)
        {
            armed = false;
            await Task.WhenAny(step, Task.Delay(250)); // Allow outstanding key-up events.
            throw new TimeoutException("Timed out waiting for the chat step.");
        }
        string status = await step;
        // A successful SendInput can return before the editor processes the
        // batch. Measure actual receipt instead of sampling at a fixed time.
        while (receivedMs < 0 && timing.ElapsedMilliseconds < 3500 && LocalFocus())
            await Task.Delay(10);
        await Task.Delay(30);
        timing.Stop();
        Require(LocalFocus(), "Lost test focus or the draft retriggered Space.");
        return status;
    }

    private static void Require(bool ok, string message)
    {
        if (!ok)
            throw new InvalidOperationException(message);
    }

    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct Input
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(10)] public ushort Scan;
        [FieldOffset(12)] public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint SendInput(uint count, [In] Input[] inputs, int size);
}
