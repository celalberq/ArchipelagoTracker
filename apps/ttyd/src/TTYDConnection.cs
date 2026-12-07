using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Drawing;

sealed class CookingPreferences
{
    public bool dark = true;
    public string room = "";
    public string slot = "";
}
static class Wire
{
    public static readonly JavaScriptSerializer Json =
        new JavaScriptSerializer { MaxJsonLength = 16000000 };
    public static Dictionary<string, object> Map(object o)
    {
        return o as Dictionary<string, object> ?? new Dictionary<string, object>();
    }
    public static object Get(object o, string k)
    {
        object v;
        return Map(o).TryGetValue(k, out v) ? v : null;
    }
    public static string S(object o)
    {
        return Convert.ToString(o, System.Globalization.CultureInfo.InvariantCulture) ?? "";
    }
    public static IEnumerable<object> List(object o)
    {
        return o as IEnumerable<object> ?? new object[0];
    }
    public static string RoomCode(string input)
    {
        var match =
            Regex.Match(input.Trim(), @"^(?:https://archipelago\.gg/room/)?([A-Za-z0-9_-]{22})/?$",
                        RegexOptions.IgnoreCase);
        return match.Success ? match.Groups[1].Value : "";
    }
    public static string Server(string input)
    {
        input = input.Trim();
        if (Regex.IsMatch(input, @"^\d{1,5}$"))
            input = "archipelago.gg:" + input;
        if (!input.Contains("://"))
            input = "wss://" + input;
        Uri uri;
        if (!Uri.TryCreate(input, UriKind.Absolute, out uri) ||
            !(uri.Scheme == "ws" || uri.Scheme == "wss") || uri.Port < 1 || uri.Port > 65535 ||
            uri.UserInfo != "" || uri.Query != "" || uri.Fragment != "" ||
            uri.AbsolutePath != "/" || !Regex.IsMatch(input, @":\d+/?$"))
            throw new Exception("Enter a room code, room link, or server:port.");
        return uri.GetLeftPart(UriPartial.Authority);
    }
    public static async Task<string> Resolve(string input)
    {
        string code = RoomCode(input);
        if (code == "")
            return Server(input);
        using (var client = new HttpClient())
        {
            client.Timeout = TimeSpan.FromSeconds(15);
            var response = await client.GetAsync("https://archipelago.gg/api/room_status/" + code);
            if (!response.IsSuccessStatusCode)
                throw new Exception("Room lookup failed. Check the code or use server:port.");
            var data = Json.DeserializeObject(await response.Content.ReadAsStringAsync());
            int port;
            if (!int.TryParse(S(Get(data, "last_port")), out port) || port < 1 || port > 65535)
                throw new Exception(
                    "Room has no port yet. Open its room page to start it, then retry.");
            return "wss://archipelago.gg:" + port;
        }
    }
}
public sealed class CookingSync
{
    public const string Game = "Paper Mario: The Thousand-Year Door";
    public bool Authenticated;
    public string Seed = "", Identity = "";
    public HashSet<string> Checked = new HashSet<string>(), Eligible = new HashSet<string>();
    public bool ItemsSynced;
    public bool ItemSyncPending;
    public List<string> Received = new List<string>();
    public Dictionary<string, string> ItemMap = new Dictionary<string, string>();
    public Dictionary<string, object> Locations = new Dictionary<string, object>();
    public void Connected(object packet)
    {
        Authenticated = true;
        Identity =
            Seed + ":" + Wire.S(Wire.Get(packet, "team")) + ":" + Wire.S(Wire.Get(packet, "slot"));
        Checked =
            new HashSet<string>(Wire.List(Wire.Get(packet, "checked_locations")).Select(Wire.S));
        Eligible = new HashSet<string>(Checked);
        Eligible.UnionWith(Wire.List(Wire.Get(packet, "missing_locations")).Select(Wire.S));
        Locations.Clear();
        ItemMap.Clear();
        Received.Clear();
        ItemsSynced = false;
        ItemSyncPending = true;
    }

    public void FinishItemSync()
    {
        if (!ItemSyncPending)
            return;
        if (!ItemsSynced)
            Received.Clear();
        ItemsSynced = true;
        ItemSyncPending = false;
    }
    public void Update(object packet)
    {
        Checked.UnionWith(Wire.List(Wire.Get(packet, "checked_locations")).Select(Wire.S));
    }
    public void Package(object packet)
    {
        var game = Wire.Get(Wire.Get(Wire.Get(packet, "data"), "games"), Game);
        ItemMap = Wire.Map(Wire.Get(game, "item_name_to_id"))
                      .ToDictionary(p => Wire.S(p.Value), p => p.Key);
        Locations = Wire.Map(Wire.Get(Wire.Get(Wire.Get(Wire.Get(packet, "data"), "games"), Game),
                                      "location_name_to_id"));
    }
    public bool Receive(object packet)
    {
        int index;
        if (!int.TryParse(Wire.S(Wire.Get(packet, "index")), out index) || index < 0)
        {
            ItemsSynced = false;
            ItemSyncPending = true;
            return false;
        }
        var items =
            Wire.List(Wire.Get(packet, "items")).Select(i => Wire.S(Wire.Get(i, "item"))).ToList();
        if (index == 0)
        {
            Received = items;
            ItemsSynced = true;
            return true;
        }
        if (!ItemsSynced || index > Received.Count)
        {
            ItemsSynced = false;
            ItemSyncPending = true;
            return false;
        }
        Received = Received.Take(index).Concat(items).ToList();
        return true;
    }
    public HashSet<string> ItemNames()
    {
        return new HashSet<string>(Received.Where(ItemMap.ContainsKey).Select(id => ItemMap[id]));
    }
    public HashSet<string> Completed()
    {
        const string prefix = "Rogueport Center: Cook ";
        return new HashSet<string>(
            Locations
                .Where(p => p.Key.StartsWith(prefix, StringComparison.Ordinal) &&
                            Checked.Contains(Wire.S(p.Value)))
                .Select(p => p.Key.Substring(prefix.Length)));
    }
}
sealed partial class CookingWindow
{
    CookingPreferences preferences = new CookingPreferences();
    Label connectionLabel;
    string connectionStatus = "Offline · manual checklist", roomPassword = "";
    CancellationTokenSource networkCancel;
    ClientWebSocket socket;
    string PreferencesPath
    {
        get {
            return Path.Combine(AppPaths.UserFolder, "settings.json");
        }
    }
    void LoadPreferences()
    {
        try
        {
            if (File.Exists(PreferencesPath))
                preferences =
                    Wire.Json.Deserialize<CookingPreferences>(File.ReadAllText(PreferencesPath)) ??
                    new CookingPreferences();
        }
        catch
        {
        }
        if (String.IsNullOrWhiteSpace(preferences.slot))
            preferences.slot = "";
    }
    void SavePreferences()
    {
        try
        {
            string temp = PreferencesPath + ".tmp";
            File.WriteAllText(temp, Wire.Json.Serialize(preferences));
            if (File.Exists(PreferencesPath))
                File.Replace(temp, PreferencesPath, null);
            else
                File.Move(temp, PreferencesPath);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Could not remember settings: " + ex.Message, "TTYD Cooking");
        }
    }
    void ApplyPalette()
    {
        paper = preferences.dark ? Color.FromArgb(20, 25, 31) : Color.FromArgb(244, 240, 230);
        surface = preferences.dark ? Color.FromArgb(30, 37, 45) : Color.White;
        red = preferences.dark ? Color.FromArgb(255, 151, 138) : Color.FromArgb(170, 41, 39);
        ForeColor = preferences.dark ? Color.FromArgb(232, 237, 242) : Color.FromArgb(34, 35, 42);
        BackColor = paper;
    }
    void ToggleTheme()
    {
        preferences.dark = !preferences.dark;
        SavePreferences();
        ApplyPalette();
        Build();
    }
    void ConnectionStatus(string text)
    {
        connectionStatus = text;
        if (connectionLabel != null && !connectionLabel.IsDisposed)
            connectionLabel.Text = text;
    }
    void StopConnection()
    {
        StopKitchen();
        if (networkCancel != null)
        {
            networkCancel.Cancel();
            networkCancel = null;
        }
        if (socket != null)
        {
            socket.Abort();
            socket.Dispose();
            socket = null;
        }
    }
    void ManualMode()
    {
        StopConnection();
        model.QueuedDish = null;
        model.LiveMode = false;
        model.ServerChecks.Clear();
        ConnectionStatus("Offline · manual checklist");
        RenderCards();
    }
    void ConnectRoom()
    {
        using (var dialog =
                   new Form { Text = "Connect TTYD Cooking", ClientSize = new Size(490, 310),
                              StartPosition = FormStartPosition.CenterParent,
                              FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false,
                              MaximizeBox = false, Font = normal, BackColor = paper,
                              ForeColor = ForeColor })
        {
            var address = new TextBox { Left = 16, Top = 40, Width = 455,
                                        Text = preferences.room ?? "", MaxLength = 500 };
            var slot = new TextBox { Left = 16, Top = 104, Width = 455, Text = preferences.slot,
                                     MaxLength = 100 };
            var password = new TextBox { Left = 16, Top = 168, Width = 455,
                                         UseSystemPasswordChar = true, Text = roomPassword };
            var error = new Label { Left = 16,
                                    Top = 203,
                                    Width = 455,
                                    Height = 50,
                                    ForeColor = red,
                                    Text = "Syncs cooking checks and found ingredients. Your " +
                                           "last room and slot are remembered." };
            var connect = new Button { Text = "Connect", Left = 280, Top = 268, Width = 90,
                                       BackColor = surface };
            var cancel = new Button { Text = "Cancel",
                                      Left = 380,
                                      Top = 268,
                                      Width = 90,
                                      DialogResult = DialogResult.Cancel,
                                      BackColor = surface };
            string[] captions = { "Room code, room link, or server:port", "Slot name",
                                  "Room password (optional; not saved)" };
            for (int i = 0; i < 3; i++)
                dialog.Controls.Add(
                    new Label { Text = captions[i], Left = 16, Top = 16 + i * 64, Width = 455 });
            foreach (Control input in new Control[] { address, slot, password })
            {
                input.BackColor = surface;
                input.ForeColor = ForeColor;
            }
            dialog.Controls.AddRange(
                new Control[] { address, slot, password, error, connect, cancel });
            dialog.AcceptButton = connect;
            dialog.CancelButton = cancel;
            connect.Click += async (sender, args) =>
            {
                if (String.IsNullOrWhiteSpace(address.Text) || String.IsNullOrWhiteSpace(slot.Text))
                {
                    error.Text = "Enter a room/server and slot name.";
                    return;
                }
                preferences.room = address.Text.Trim();
                preferences.slot = slot.Text.Trim();
                SavePreferences();
                string requestedSlot = preferences.slot, requestedPassword = password.Text;
                connect.Enabled = false;
                error.Text = "Looking up room…";
                try
                {
                    string url = await Wire.Resolve(preferences.room);
                    if (dialog.IsDisposed || !dialog.Visible)
                        return;
                    roomPassword = requestedPassword;
                    dialog.Close();
                    BeginConnection(url, requestedSlot, requestedPassword);
                }
                catch (Exception ex)
                {
                    if (!dialog.IsDisposed)
                    {
                        error.Text = ex.Message;
                        connect.Enabled = true;
                    }
                }
            };
            dialog.ShowDialog(this);
        }
    }
    void BeginConnection(string url, string slot, string password)
    {
        StopConnection();
        model.QueuedDish = null;
        model.LiveMode = true;
        model.LiveLocationsKnown = false;
        model.EligibleCooking.Clear();
        model.ServerChecks.Clear();
        version.SelectedIndex = 0;
        model.Version = "us";
        RenderCards();
        activeSlot = slot;
        StartKitchen();
        networkCancel = new CancellationTokenSource();
        RunConnection(url, slot, password, networkCancel.Token);
    }
    async void RunConnection(string url, string slot, string password, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            using (var client = new ClientWebSocket())
            {
                socket = client;
                var sync = new CookingSync();
                activeSync = sync;
                RefreshKitchen();
                bool refused = false;
                try
                {
                    ConnectionStatus("Connecting · " + slot);
                    await client.ConnectAsync(new Uri(url), token);
                    var buffer = new byte[16384];
                    while (client.State == WebSocketState.Open && !token.IsCancellationRequested)
                    {
                        using (var message = new MemoryStream())
                        {
                            WebSocketReceiveResult part;
                            do
                            {
                                part = await client.ReceiveAsync(new ArraySegment<byte>(buffer),
                                                                 token);
                                if (part.MessageType == WebSocketMessageType.Close)
                                    break;
                                message.Write(buffer, 0, part.Count);
                                if (message.Length > 16000000)
                                    throw new Exception("Server message is too large.");
                            } while (!part.EndOfMessage);
                            if (part.MessageType == WebSocketMessageType.Close)
                                break;
                            if (part.MessageType != WebSocketMessageType.Text)
                                continue;
                            var packets = Wire.List(Wire.Json.DeserializeObject(
                                Encoding.UTF8.GetString(message.ToArray())));
                            foreach (var packet in packets)
                            {
                                token.ThrowIfCancellationRequested();
                                string cmd = Wire.S(Wire.Get(packet, "cmd"));
                                if (cmd == "RoomInfo")
                                {
                                    sync.Seed = Wire.S(Wire.Get(packet, "seed_name"));
                                    var connect = new Dictionary<string, object> {
                                        { "cmd", "Connect" },
                                        { "game", CookingSync.Game },
                                        { "name", slot },
                                        { "password", password == "" ? null : password },
                                        { "uuid", "ttyd-native-cooking" },
                                        { "version",
                                          new Dictionary<string, object> { { "major", 0 },
                                                                           { "minor", 6 },
                                                                           { "build", 7 },
                                                                           { "class",
                                                                             "Version" } } },
                                        { "items_handling", 7 },
                                        { "tags", new[] { "Tracker", "NoText" } },
                                        { "slot_data", false }
                                    };
                                    await Send(client, new object[] { connect }, token);
                                }
                                else if (cmd == "ConnectionRefused")
                                {
                                    refused = true;
                                    ConnectionStatus(
                                        "Connection refused: " +
                                        String.Join(
                                            ", ",
                                            Wire.List(Wire.Get(packet, "errors")).Select(Wire.S)) +
                                        " · click Connect to correct it.");
                                    break;
                                }
                                else if (cmd == "Connected")
                                {
                                    sync.Connected(packet);
                                    model.LiveLocationsKnown = false;
                                    model.EligibleCooking.Clear();
                                    model.ServerChecks.Clear();
                                    RenderCards();
                                    await Send(
                                        client,
                                        new object[] { new { cmd = "GetDataPackage",
                                                             games = new[] { CookingSync.Game } },
                                                       new { cmd = "Sync" },
                                                       new { cmd = "Get", keys = new string[0] } },
                                        token);
                                    ConnectionStatus("Connected · " + slot +
                                                     " · loading cooking checks…");
                                }
                                else if (cmd == "DataPackage")
                                {
                                    sync.Package(packet);
                                    model.LiveLocationsKnown = sync.Locations.Count > 0;
                                    model.EligibleCooking = new HashSet<string>(
                                        sync.Locations
                                            .Where(p =>
                                                       p.Key.StartsWith("Rogueport Center: Cook ",
                                                                        StringComparison.Ordinal) &&
                                                       sync.Eligible.Contains(Wire.S(p.Value)))
                                            .Select(p => p.Key.Substring(
                                                        "Rogueport Center: Cook ".Length)));
                                    RenderCards();
                                }
                                else if (cmd == "ReceivedItems")
                                {
                                    if (!sync.Receive(packet))
                                        await Send(client,
                                                   new object[] { new { cmd = "Sync" },
                                                                  new { cmd = "Get",
                                                                        keys = new string[0] } },
                                                   token);
                                }
                                else if (cmd == "Retrieved")
                                {
                                    sync.FinishItemSync();
                                }
                                else if (cmd == "RoomUpdate")
                                {
                                    sync.Update(packet);
                                }
                                else if (cmd == "InvalidPacket")
                                {
                                    ConnectionStatus("AP rejected request: " +
                                                     Wire.S(Wire.Get(packet, "text")));
                                }
                                RefreshKitchen();
                                if (sync.Authenticated && sync.Locations.Count > 0)
                                {
                                    var checks = sync.Completed();
                                    if (!model.ServerChecks.SetEquals(checks))
                                    {
                                        model.ServerChecks = checks;
                                        RenderCards();
                                    }
                                    bool hasCooking = sync.Locations.Any(
                                        p => p.Key.StartsWith("Rogueport Center: Cook ",
                                                              StringComparison.Ordinal) &&
                                             sync.Eligible.Contains(Wire.S(p.Value)));
                                    ConnectionStatus(
                                        hasCooking
                                            ? "Live · " + slot + " · checks and ingredients synced"
                                            : "Connected · " + slot +
                                                  " · no cooking checks enabled in this slot");
                                }
                            }
                            if (refused)
                                break;
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    if (!token.IsCancellationRequested)
                        ConnectionStatus("Disconnected: " + ex.Message +
                                         " · retrying; showing cached checks");
                }
                finally
                {
                    sync.Authenticated = false;
                    if (!token.IsCancellationRequested)
                        RefreshKitchen();
                    if (Object.ReferenceEquals(socket, client))
                        socket = null;
                }
                if (refused || token.IsCancellationRequested)
                    return;
            }
            ConnectionStatus("Disconnected · retrying; showing cached checks");
            try
            {
                await Task.Delay(5000, token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
    static void ConnectionSelfTest()
    {
        Assert(Wire.Server("12345") == "wss://archipelago.gg:12345", "port shorthand");
        Assert(Wire.Server("ws://localhost:38281") == "ws://localhost:38281", "local server");
        Assert(Wire.RoomCode("https://archipelago.gg/room/AAAAAAAAAAAAAAAAAAAAAA") ==
                   "AAAAAAAAAAAAAAAAAAAAAA",
               "room link");
        bool invalid = false;
        try
        {
            Wire.Server("https://wrong.example:123");
        }
        catch
        {
            invalid = true;
        }
        Assert(invalid, "invalid scheme");
        var sync = new CookingSync();
        sync.Seed = "seed-one";
        sync.Connected(Wire.Json.DeserializeObject(
            "{\"team\":0,\"slot\":1,\"checked_locations\":[100],\"missing_locations\":[101]}"));
        var packet = new Dictionary<string, object> {
            { "data",
              new Dictionary<string, object> {
                  { "games",
                    new Dictionary<string, object> {
                        { CookingSync.Game,
                          new Dictionary<string, object> { { "location_name_to_id", new Dictionary<string, object> { { "Rogueport Center: Cook Shroom Fry",
                                                                                                                       100 },
                                                                                                                     { "Rogueport Center: Cook Choco Cake",
                                                                                                                       101 },
                                                                                                                     { "Other check",
                                                                                                                       102 } } } } }
                    } }
              } }
        };
        sync.Package(packet);
        Assert(sync.Completed().SetEquals(new[] { "Shroom Fry" }), "checked location names");
        sync.Update(Wire.Json.DeserializeObject("{\"checked_locations\":[101]}"));
        Assert(sync.Completed().Count == 2, "live RoomUpdate");
        sync.Seed = "seed-two";
        sync.Connected(Wire.Json.DeserializeObject(
            "{\"team\":0,\"slot\":2,\"checked_locations\":[],\"missing_locations\":[100,101]}"));
        sync.Package(packet);
        Assert(sync.Completed().Count == 0 && sync.Identity == "seed-two:0:2",
               "new room clears checks");
        var saved =
            new CookingPreferences { dark = false, room = "room-input", slot = "Custom slot" };
        var restored = Wire.Json.Deserialize<CookingPreferences>(Wire.Json.Serialize(saved));
        Assert(!restored.dark && restored.room == saved.room && restored.slot == saved.slot,
               "preferences roundtrip");
    }
    static Task Send(ClientWebSocket client, object packets, CancellationToken token)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(Wire.Json.Serialize(packets));
        return client.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true,
                                token);
    }
}
