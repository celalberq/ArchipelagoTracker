using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;

static class Json
{
    public static JavaScriptSerializer Serializer =
        new JavaScriptSerializer { MaxJsonLength = 8000000 };
    public static Dictionary<string, object> Map(object o)
    {
        return o as Dictionary<string, object> ?? new Dictionary<string, object>();
    }
    public static object Get(object o, string key)
    {
        object v;
        return Map(o).TryGetValue(key, out v) ? v : null;
    }
    public static string Str(object o)
    {
        return o == null ? ""
                         : Convert.ToString(o, System.Globalization.CultureInfo.InvariantCulture);
    }
    public static string S(object o, string key)
    {
        return Str(Get(o, key));
    }
    public static IEnumerable<object> Items(object o)
    {
        return (o as IEnumerable<object>) ?? new object[0];
    }
    public static Dictionary<string, object> Read(string path)
    {
        return Map(Serializer.DeserializeObject(File.ReadAllText(path)));
    }
    public static void Save(string path, object data)
    {
        string temp = path + ".tmp";
        File.WriteAllText(temp, Serializer.Serialize(data));
        if (File.Exists(path))
            File.Replace(temp, path, null);
        else
            File.Move(temp, path);
    }
}
static class ConnectionInput
{
    public static string RoomCode(string value)
    {
        value = value.Trim();
        if (Regex.IsMatch(value, @"^[A-Za-z0-9_-]{22}$"))
            return value;
        var match = Regex.Match(value, @"^https://archipelago\.gg/room/([A-Za-z0-9_-]{22})/?$",
                                RegexOptions.IgnoreCase);
        return match.Success ? match.Groups[1].Value : "";
    }
    public static string Server(string value)
    {
        value = value.Trim();
        if (Regex.IsMatch(value, @"^\d{1,5}$"))
            value = "archipelago.gg:" + value;
        if (!value.Contains("://"))
            value = "wss://" + value;
        Uri uri;
        if (!Uri.TryCreate(value, UriKind.Absolute, out uri) ||
            !(uri.Scheme == "ws" || uri.Scheme == "wss") || uri.Port < 1 || uri.Port > 65535 ||
            uri.UserInfo != "" || uri.Query != "" || uri.Fragment != "" ||
            uri.AbsolutePath != "/" || !Regex.IsMatch(value, @":\d+/?$"))
            throw new Exception(
                "Enter a room code, room link, or server:port (for example archipelago.gg:12345).");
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
                throw new Exception("Room lookup failed (" + (int)response.StatusCode +
                                    "). Check the room code or paste its server:port.");
            var data =
                Json.Serializer.DeserializeObject(await response.Content.ReadAsStringAsync());
            int port;
            if (!int.TryParse(Json.S(data, "last_port"), out port) || port < 1 || port > 65535)
                throw new Exception("This room has no server port yet. Open its room page to " +
                                    "start it, then try Connect again.");
            return "wss://archipelago.gg:" + port;
        }
    }
}
sealed class Tile : Button
{
    public string SourceName = "", DestinationName = "", Marker = "";
    public bool Alert, HasNote, Dim;
    public Color Fill = Color.FromArgb(23, 34, 40), Ink = Color.FromArgb(163, 188, 199);
    public Tile()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint,
                 true);
        FlatStyle = FlatStyle.Flat;
        TabStop = true;
        Margin = new Padding(3);
        Cursor = Cursors.Hand;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(Fill);
        using (var pen =
                   new Pen(Focused ? Color.FromArgb(188, 232, 121) : Color.FromArgb(58, 77, 85),
                           Focused ? 2 : 1)) g.DrawRectangle(pen, 1, 1, Width - 3, Height - 3);
        Color color = Dim ? Color.FromArgb(95, 108, 115) : Color.FromArgb(193, 210, 218);
        TextRenderer.DrawText(
            g, SourceName, Font,
            new Rectangle(8, Math.Max(3, Height / 2 - 19), Width - (Alert ? 35 : 15), 19), color,
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, DestinationName, Font,
                              new Rectangle(8, Height / 2 + 1, Width - 15, 20), Dim ? color : Ink,
                              TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        if (Alert)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Point[] p = { new Point(Width - 18, 7), new Point(Width - 8, 25),
                          new Point(Width - 28, 25) };
            using (var b = new SolidBrush(Color.FromArgb(255, 211, 107))) g.FillPolygon(b, p);
            TextRenderer.DrawText(g, "!", Font, new Rectangle(Width - 24, 9, 15, 17), Color.Black,
                                  TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
        }
        if (HasNote)
            using (var b = new SolidBrush(Color.FromArgb(244, 204, 127)))
                g.FillEllipse(b, Width - 7, Height - 7, 3, 3);
    }
}
sealed class TrackerWindow : Form
{
    readonly string root = AppDomain.CurrentDomain.BaseDirectory;
    readonly string userFolder = UserStorage.ForApp("spicy");
    string work, statePath, feedPath, identity = "", lastText = "",
                                      feedError = "Starting logic tracker…";
    Dictionary<string, object> catalog, roomMap, state, boards,
        active = new Dictionary<string, object>();
    Dictionary<string, object> entries = new Dictionary<string, object>();
    Dictionary<string, Dictionary<string, object>> destinations =
        new Dictionary<string, Dictionary<string, object>>();
    List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
    List<Tile> tiles = new List<Tile>();
    HashSet<string> checkRooms = new HashSet<string>(), available = new HashSet<string>();
    readonly TableLayoutPanel grid =
        new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(7),
                               BackColor = Color.FromArgb(16, 22, 25) };
    readonly Label status =
        new Label { AutoSize = false, Dock = DockStyle.Bottom, Height = 42,
                    Padding = new Padding(10, 4, 4, 2), ForeColor = Color.FromArgb(180, 199, 207) };
    readonly FlowLayoutPanel toolbar =
        new FlowLayoutPanel { Dock = DockStyle.Top, Height = 38, Padding = new Padding(7, 5, 0, 0),
                              WrapContents = false };
    readonly TextBox search = new TextBox { Width = 120 };
    readonly ComboBox columns =
        new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 48 };
    readonly ToolTip tips = new ToolTip { AutoPopDelay = 15000 };
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 2000 };
    Process runtime;
    string connectionInput = "", connectionUrl = "", slotName = "", connectionPassword = "";
    double startedAt;
    bool fresh, verified, closing;
    double updated;
    public TrackerWindow(bool testMode = false)
    {
        work = Path.Combine(root, "data", "spicy");
        statePath = Path.Combine(userFolder, "native-state.json");
        feedPath =
            Path.Combine(userFolder, "tracker_status", "spicy-board-native", "native-board.json");
        Text = "Spicy64 Tracker";
        Icon = new Icon(Path.Combine(work, "app-icon.ico"));
        BackColor = Color.FromArgb(16, 22, 25);
        ForeColor = Color.FromArgb(231, 239, 241);
        Font = new Font("Segoe UI", 9);
        Size = new Size(800, 920);
        MinimumSize = new Size(440, 500);
        StartPosition = FormStartPosition.CenterScreen;
        catalog = Json.Read(Path.Combine(work, "catalog.json"));
        roomMap =
            Json.Map(Json.Get(Json.Read(Path.Combine(work, "room-map.json")), "destinations"));
        foreach (var d in Json.Items(Json.Get(catalog, "destinations")))
            destinations[Json.S(d, "id")] = Json.Map(d);
        var all = Json.Items(Json.Get(catalog, "rows"))
                      .Select(Json.Map)
                      .ToDictionary(r => Json.S(r, "id"));
        foreach (var id in Json.Items(Json.Get(catalog, "displayOrder")))
            rows.Add(all[Json.Str(id)]);
        state = new Dictionary<string, object>();
        try
        {
            if (File.Exists(statePath))
                state = Json.Read(statePath);
        }
        catch (Exception)
        {
            feedError = "Saved state could not be read; original file preserved.";
            statePath = Path.Combine(userFolder, "native-recovered-state.json");
        }
        var savedConnection = Json.Get(state, "connection");
        connectionInput = Json.S(savedConnection, "input");
        slotName = Json.S(savedConnection, "slot");
        if (slotName == "")
            slotName = "";
        if (connectionInput == "")
            try
            {
                connectionInput =
                    Json.S(Json.Get(Json.Read(Path.Combine(userFolder, "APSettings.json")),
                                    "archipelago_connection_data"),
                           "url");
            }
            catch (IOException)
            {
            }
        boards = Json.Map(Json.Get(state, "boards"));
        state["boards"] = boards;
        identity = Json.S(state, "active");
        if (boards.ContainsKey(identity))
        {
            active = Json.Map(boards[identity]);
            entries = Json.Map(Json.Get(active, "auto"));
        }
        Controls.Add(grid);
        Controls.Add(status);
        Controls.Add(toolbar);
        search.BackColor = Color.FromArgb(29, 42, 48);
        search.ForeColor = ForeColor;
        columns.BackColor = search.BackColor;
        columns.ForeColor = ForeColor;
        toolbar.WrapContents = true;
        Resize += (s, e) =>
        { toolbar.Height = ClientSize.Width < 600 ? 70 : 38; };
        AddButton("Connect", ConnectDialog);
        AddButton("Backup", Export);
        AddButton("Import", Import);
        var pin =
            new CheckBox { Text = "On top", AutoSize = true, Padding = new Padding(3, 1, 0, 0) };
        pin.CheckedChanged += (s, e) => TopMost = pin.Checked;
        toolbar.Controls.Add(pin);
        columns.Items.AddRange(new object[] { "2", "3", "4", "5", "6" });
        columns.SelectedItem = "4";
        columns.SelectedIndexChanged += (s, e) => LayoutTiles();
        toolbar.Controls.Add(columns);
        search.TextChanged += (s, e) => Render();
        toolbar.Controls.Add(search);
        tips.SetToolTip(search, "Highlight matching rooms or notes");
        foreach (var row in rows)
        {
            var tile = new Tile { Dock = DockStyle.Fill, Font = Font };
            var captured = row;
            tile.Click += (s, e) => Edit(captured);
            tiles.Add(tile);
            grid.Controls.Add(tile);
        }
        feedError = "Click Connect to choose a room and slot.";
        LayoutTiles();
        Render();
        timer.Tick += (s, e) =>
        {
            if (runtime != null)
                ReadFeed();
        };
        if (!testMode)
        {
            timer.Start();
            feedError = "Click Connect to choose a room and slot.";
        }
        FormClosed += (s, e) =>
        {
            closing = true;
            timer.Stop();
            StopRuntime();
            Save();
            tips.Dispose();
        };
    }
    void RememberConnection(string input, string slot)
    {
        state["connection"] =
            new Dictionary<string, object> { { "input", input }, { "slot", slot } };
        connectionInput = input;
        Save();
    }
    void ConnectDialog()
    {
        using (var dialog =
                   new Form { Text = "Connect to Spicy64 room", ClientSize = new Size(490, 300),
                              StartPosition = FormStartPosition.CenterParent,
                              FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false,
                              MaximizeBox = false, Font = Font, BackColor = BackColor,
                              ForeColor = ForeColor })
        {
            var addressLabel = new Label { Text = "Room code, room link, or server:port", Left = 16,
                                           Top = 16, Width = 450 };
            var address = new TextBox { Left = 16, Top = 40, Width = 455, Text = connectionInput,
                                        MaxLength = 500 };
            var slotLabel = new Label { Text = "Slot name", Left = 16, Top = 76, Width = 450 };
            var slot = new TextBox { Left = 16, Top = 100, Width = 455,
                                     Text = Json.S(Json.Get(state, "connection"), "slot") == ""
                                                ? slotName
                                                : Json.S(Json.Get(state, "connection"), "slot"),
                                     MaxLength = 100 };
            var passwordLabel = new Label { Text = "Room password (optional; not saved)", Left = 16,
                                            Top = 136, Width = 450 };
            var password = new TextBox { Left = 16, Top = 160, Width = 455,
                                         UseSystemPasswordChar = true, Text = connectionPassword };
            var error =
                new Label { Left = 16,
                            Top = 196,
                            Width = 455,
                            Height = 48,
                            ForeColor = Color.FromArgb(244, 204, 127),
                            Text = "Your last room and slot are remembered on this computer." };
            var connect = new Button { Text = "Connect", Left = 280, Top = 258, Width = 90 };
            var cancel = new Button { Text = "Cancel", Left = 380, Top = 258, Width = 90,
                                      DialogResult = DialogResult.Cancel };
            foreach (Control input in new Control[] { address, slot, password })
            {
                input.BackColor = Color.FromArgb(29, 42, 48);
                input.ForeColor = ForeColor;
            }
            dialog.Controls.AddRange(new Control[] { addressLabel, address, slotLabel, slot,
                                                     passwordLabel, password, error, connect,
                                                     cancel });
            dialog.AcceptButton = connect;
            dialog.CancelButton = cancel;
            connect.Click += async (sender, args) =>
            {
                if (String.IsNullOrWhiteSpace(slot.Text) || String.IsNullOrWhiteSpace(address.Text))
                {
                    error.Text = "Enter both a room/server and a slot name.";
                    return;
                }
                string requestedInput = address.Text.Trim(), requestedSlot = slot.Text.Trim(),
                       requestedPassword = password.Text;
                RememberConnection(requestedInput, requestedSlot);
                connect.Enabled = false;
                address.Enabled = false;
                slot.Enabled = false;
                error.Text = "Looking up room…";
                try
                {
                    string resolved = await ConnectionInput.Resolve(requestedInput);
                    if (dialog.IsDisposed || !dialog.Visible)
                        return;
                    connectionUrl = resolved;
                    slotName = requestedSlot;
                    connectionPassword = requestedPassword;
                    dialog.DialogResult = DialogResult.OK;
                    dialog.Close();
                    StartRuntime();
                }
                catch (Exception ex)
                {
                    if (!dialog.IsDisposed)
                    {
                        error.Text = ex.Message;
                        connect.Enabled = true;
                        address.Enabled = true;
                        slot.Enabled = true;
                    }
                }
            };
            dialog.ShowDialog(this);
        }
    }
    void AddButton(string name, Action action)
    {
        var b = new Button { Text = name,
                             AutoSize = true,
                             Height = 26,
                             FlatStyle = FlatStyle.Flat,
                             BackColor = Color.FromArgb(29, 42, 48),
                             Margin = new Padding(0, 0, 5, 0) };
        b.Click += (s, e) => action();
        toolbar.Controls.Add(b);
    }
    void LayoutTiles()
    {
        int n = 4;
        int.TryParse(Json.Str(columns.SelectedItem), out n);
        n = Math.Max(2, n);
        grid.SuspendLayout();
        grid.ColumnStyles.Clear();
        grid.RowStyles.Clear();
        grid.ColumnCount = n;
        grid.RowCount = (rows.Count + n - 1) / n;
        for (int c = 0; c < n; c++)
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / n));
        for (int r = 0; r < grid.RowCount; r++)
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f / grid.RowCount));
        for (int i = 0; i < tiles.Count; i++)
            grid.SetCellPosition(tiles[i], new TableLayoutPanelCellPosition(i % n, i / n));
        grid.ResumeLayout();
    }
    void StopRuntime()
    {
        if (runtime != null)
        {
            try
            {
                if (!runtime.HasExited)
                {
                    runtime.Kill();
                    runtime.WaitForExit(3000);
                }
            }
            catch (InvalidOperationException)
            {
            }
            runtime.Dispose();
            runtime = null;
        }
    }

    void ConfigureRuntime()
    {
        string path = Path.Combine(userFolder, "APSettings.json");
        var config = File.Exists(path) ? Json.Read(path) : new Dictionary<string, object>();
        var tracker = Json.Map(Json.Get(config, "universal_tracker"));
        string executable = Json.S(tracker, "executable_path");
        executable = DependencyPaths.Choose(this, "archipelago", root, executable);
        tracker["executable_path"] = executable;
        config["universal_tracker"] = tracker;
        if (!config.ContainsKey("tracker_yaml_directory"))
            config["tracker_yaml_directory"] = ".";
        Json.Save(path, config);
    }
    void StartRuntime()
    {
        StopRuntime();
        lastText = "";
        fresh = false;
        verified = false;
        startedAt = (DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;
        identity = "";
        active = new Dictionary<string, object>();
        entries = new Dictionary<string, object>();
        available.Clear();
        checkRooms.Clear();
        feedError = "Connecting to " + connectionUrl + " as " + slotName + "…";
        Render();
        try
        {
            ConfigureRuntime();
            var start = new ProcessStartInfo {
                FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
                                        @"WindowsPowerShell\v1.0\powershell.exe"),
                Arguments =
                    "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" +
                    Path.Combine(root, "runtime", "TrackerRuntime.ps1") + "\" -ScriptFile \"" +
                    Path.Combine(root, "runtime", "TrackerRuntime.py") + "\" -CounterRoot \"" +
                    root.TrimEnd(Path.DirectorySeparatorChar) + "\" -DataRoot \"" + userFolder +
                    "\" -Slot unused -Session spicy-board-native",
                WorkingDirectory = root,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true
            };
            start.EnvironmentVariables["COUNTER_NATIVE_CONNECTION"] = Json.Serializer.Serialize(
                new { url = connectionUrl, slot = slotName, password = connectionPassword });
            runtime = new Process { StartInfo = start, EnableRaisingEvents = true };
            runtime.ErrorDataReceived += (s, e) =>
            {
                if (!String.IsNullOrWhiteSpace(e.Data))
                    try
                    {
                        File.AppendAllText(Path.Combine(userFolder, "native-runtime.log"),
                                           e.Data + Environment.NewLine);
                    }
                    catch (IOException)
                    {
                    }
            };
            runtime.Start();
            runtime.BeginErrorReadLine();
            runtime.BeginOutputReadLine();
        }
        catch (Exception ex)
        {
            feedError = "Could not start: " + ex.Message;
            Render();
        }
    }
    void ReadFeed()
    {
        try
        {
            if (runtime == null && startedAt > 0)
                return;
            if (!File.Exists(feedPath))
            {
                if (runtime != null && runtime.HasExited)
                    feedError =
                        "Logic tracker exited. See native-runtime.log; click Connect to retry.";
                Render();
                return;
            }
            string text = File.ReadAllText(feedPath);
            double age = (DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds - updated;
            if (text == lastText)
            {
                if (fresh && age > 20)
                {
                    fresh = false;
                    feedError = "Logic feed stale · cached discoveries";
                    Render();
                }
                return;
            }
            var data = Json.Map(Json.Serializer.DeserializeObject(text));
            lastText = text;
            double.TryParse(Json.S(data, "updated"), System.Globalization.NumberStyles.Any,
                            System.Globalization.CultureInfo.InvariantCulture, out updated);
            if (updated < startedAt)
                return;
            fresh = (DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds - updated <= 20;
            verified = Json.S(data, "status") == "ok";
            feedError = Json.S(data, "message");
            var board = Json.Get(data, "native_board");
            if (board != null && Json.S(data, "slot") == slotName)
            {
                string next = Json.Serializer.Serialize(Json.Get(data, "board_identity"));
                if (next != identity)
                {
                    identity = next;
                    if (!boards.ContainsKey(identity))
                        boards[identity] = new Dictionary<string, object>();
                    active = Json.Map(boards[identity]);
                    state["active"] = identity;
                }
                entries = Json.Map(Json.Get(board, "entries"));
                checkRooms = new HashSet<string>(
                    Json.Items(Json.Get(board, "check_rooms")).Select(Json.Str));
                available = new HashSet<string>(
                    Json.Items(Json.Get(board, "available_zones")).Select(Json.Str));
                string serialized = Json.Serializer.Serialize(entries);
                if (serialized != Json.Serializer.Serialize(Json.Get(active, "auto")))
                {
                    active["auto"] = entries;
                    Save();
                }
            }
            if (!fresh)
                feedError = "Logic feed stale · cached discoveries";
            else if (!verified && feedError == "")
                feedError = Json.S(data, "status");
            Render();
        }
        catch (IOException)
        {
        }
        catch (Exception ex)
        {
            fresh = false;
            feedError = "Cannot read logic: " + ex.Message;
            Render();
        }
    }
    Dictionary<string, object> Manual()
    {
        var m = Json.Map(Json.Get(active, "manual"));
        active["manual"] = m;
        return m;
    }
    void Save()
    {
        try
        {
            Json.Save(statePath, state);
        }
        catch (Exception ex)
        {
            if (!closing)
                status.Text = "Could not save notes: " + ex.Message;
        }
    }
    string DestName(string id, bool shortName)
    {
        return destinations.ContainsKey(id) ? Json.S(destinations[id], shortName ? "short" : "name")
                                            : "Unknown — not reported yet";
    }
    void Render()
    {
        int known = 0, alerts = 0;
        var manual = Manual();
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            string id = Json.S(row, "id");
            var auto = Json.Get(entries, id);
            var note = Json.Get(manual, id);
            string dest = Json.S(note, "dest");
            if (dest == "")
                dest = Json.S(auto, "dest");
            if (dest != "")
                known++;
            bool alert =
                fresh && verified && available.Contains(id) && Json.S(auto, "type") != "found";
            if (alert)
                alerts++;
            bool logicKnown = fresh && verified && dest != "" && roomMap.ContainsKey(dest);
            bool check = logicKnown && checkRooms.Contains(Json.Str(roomMap[dest]));
            Color fill = !logicKnown ? Color.FromArgb(23, 34, 40)
                         : check     ? Color.FromArgb(35, 85, 49)
                                     : Color.FromArgb(49, 30, 34);
            Color ink = !logicKnown ? Color.FromArgb(163, 188, 199)
                        : check     ? Color.FromArgb(200, 233, 159)
                                    : Color.FromArgb(242, 170, 166);
            string marker = Json.S(note, "marker");
            string bottom = (dest == "" ? "→ ?" : "→ " + DestName(dest, true)) +
                            (marker == "done"      ? " ✓"
                             : marker == "blocked" ? " • revisit"
                                                   : "");
            string source = Json.S(row, "short");
            string tooltip = Json.S(row, "name") + "\n" + DestName(dest, false) + "\n" +
                             (alert ? "⚠ Accessible unexplored loading zone\n" : "") +
                             (!logicKnown ? "Room logic unavailable"
                              : check     ? "Unchecked check in logic in this room"
                                          : "No unchecked check in logic in this room") +
                             "\n" + Json.S(note, "note");
            bool dim =
                search.Text.Length > 0 &&
                (source + " " + tooltip).IndexOf(search.Text, StringComparison.OrdinalIgnoreCase) <
                    0;
            var t = tiles[i];
            string signature = source + bottom + tooltip + dim + fill.ToArgb();
            if (Json.Str(t.Tag) != signature)
            {
                t.Tag = signature;
                t.SourceName = source;
                t.DestinationName = bottom;
                t.Alert = alert;
                t.HasNote = Json.S(note, "note") != "";
                t.Fill = fill;
                t.Ink = ink;
                t.Dim = dim;
                t.AccessibleName = tooltip;
                tips.SetToolTip(t, tooltip);
                t.Invalidate();
            }
        }
        string message = fresh && verified ? "Live · " + slotName : feedError;
        status.Text = known + " / " + rows.Count + " known   ·   ⚠ " + alerts +
                      " accessible zones   ·   " + message +
                      ("\nGreen: check in logic   Red: no check   Grey: unknown   ·   Click a " +
                       "room for notes");
    }
    void Edit(Dictionary<string, object> row)
    {
        string id = Json.S(row, "id");
        var m = Json.Get(Manual(), id);
        using (var dialog = new Form { Text = Json.S(row, "name"), Size = new Size(530, 360),
                                       StartPosition = FormStartPosition.CenterParent,
                                       MinimizeBox = false, MaximizeBox = false, Font = Font,
                                       BackColor = BackColor, ForeColor = ForeColor })
        {
            var info = new Label { Left = 15, Top = 15, Width = 480, Height = 48,
                                   Text = "Automatic: " +
                                          DestName(Json.S(Json.Get(entries, id), "dest"), false) +
                                          "\n" + Json.S(row, "hint") };
            var dest = new ComboBox { Left = 15, Top = 75, Width = 480,
                                      DropDownStyle = ComboBoxStyle.DropDownList };
            var ids = new List<string> { "" };
            dest.Items.Add("Use automatic destination");
            foreach (var d in destinations)
            {
                ids.Add(d.Key);
                dest.Items.Add(Json.S(d.Value, "name"));
            }
            dest.SelectedIndex = Math.Max(0, ids.IndexOf(Json.S(m, "dest")));
            var marker = new ComboBox { Left = 15, Top = 110, Width = 240,
                                        DropDownStyle = ComboBoxStyle.DropDownList };
            marker.Items.AddRange(new object[] { "No marker", "Blocked / revisit", "Finished" });
            marker.SelectedIndex = Json.S(m, "marker") == "blocked" ? 1
                                   : Json.S(m, "marker") == "done"  ? 2
                                                                    : 0;
            var note = new TextBox { Left = 15,
                                     Top = 145,
                                     Width = 480,
                                     Height = 100,
                                     Multiline = true,
                                     MaxLength = 1500,
                                     Text = Json.S(m, "note") };
            var save = new Button { Text = "Save", Left = 315, Top = 265, Width = 85,
                                    DialogResult = DialogResult.OK };
            var cancel = new Button { Text = "Cancel", Left = 410, Top = 265, Width = 85,
                                      DialogResult = DialogResult.Cancel };
            foreach (Control input in new Control[] { dest, marker, note })
            {
                input.BackColor = Color.FromArgb(29, 42, 48);
                input.ForeColor = ForeColor;
            }
            dialog.Controls.AddRange(new Control[] { info, dest, marker, note, save, cancel });
            dialog.AcceptButton = save;
            dialog.CancelButton = cancel;
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                Manual()[id] =
                    new Dictionary<string, object> { { "dest", ids[dest.SelectedIndex] },
                                                     { "marker",
                                                       marker.SelectedIndex == 1   ? "blocked"
                                                       : marker.SelectedIndex == 2 ? "done"
                                                                                   : "" },
                                                     { "note", note.Text } };
                if (identity == "")
                {
                    identity = "manual";
                    boards[identity] = active;
                    state["active"] = identity;
                }
                Save();
                Render();
            }
        }
    }
    void Export()
    {
        using (var d = new SaveFileDialog {
            Filter = "Board backup (*.json)|*.json", FileName = "Spicy64-entrance-board.json"
        }) if (d.ShowDialog(this) == DialogResult.OK)
        try
        {
            var b = new Dictionary<string, object> { { "label", slotName },
                                                     { "auto", entries },
                                                     { "manual", Manual() } };
            File.WriteAllText(d.FileName,
                              Json.Serializer.Serialize(
                                  new { format = "spicy64-live-board", version = 1, board = b }));
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Backup failed");
        }
    }
    void Import()
    {
        using (var d = new OpenFileDialog {
            Filter = "Board backup (*.json)|*.json"
        }) if (d.ShowDialog(this) == DialogResult.OK)
        try
        {
            if (new FileInfo(d.FileName).Length > 1000000)
                throw new Exception("Backup too large.");
            var data = Json.Read(d.FileName);
            if (Json.S(data, "format") != "spicy64-live-board" || Json.S(data, "version") != "1")
                throw new Exception("Not a Spicy64 board backup.");
            var imported = Json.Map(Json.Get(Json.Get(data, "board"), "manual"));
            var validIds = new HashSet<string>(rows.Select(r => Json.S(r, "id")));
            foreach (var item in imported)
            {
                string target = Json.S(item.Value, "dest"), mark = Json.S(item.Value, "marker");
                if (!validIds.Contains(item.Key) ||
                    (target != "" && !destinations.ContainsKey(target)) ||
                    Json.S(item.Value, "note").Length > 1500 ||
                    !(mark == "" || mark == "blocked" || mark == "done"))
                    throw new Exception("Invalid note or destination.");
            }
            if (identity == "")
                throw new Exception("Wait for the current run to connect before importing notes.");
            if (MessageBox.Show(
                    this,
                    "Merge these notes into the current run? Matching room notes will be replaced.",
                    "Import notes", MessageBoxButtons.OKCancel) != DialogResult.OK)
                return;
            foreach (var item in imported)
                Manual()[item.Key] = item.Value;
            Save();
            Render();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Import failed");
        }
    }
}
static class Spicy64App
{
    [STAThread]
    static void Main()
    {
        bool created;
        using (var mutex = new Mutex(true, "Local\\ArchipelagoSuiteSpicy", out created))
        {
            if (!created)
                return;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                Application.Run(new TrackerWindow());
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.ToString(), "Spicy64 Tracker", MessageBoxButtons.OK,
                                MessageBoxIcon.Error);
            }
        }
    }
}
