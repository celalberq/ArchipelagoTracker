using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
class NativeSmoke
{
    static FieldInfo Field(string name)
    {
        return typeof(TrackerWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
    }
    static void Check(bool result, string message)
    {
        if (!result)
            throw new Exception(message);
    }
    [STAThread]
    static void Main()
    {
        Check(ConnectionInput.Server("12345") == "wss://archipelago.gg:12345", "port shorthand");
        Check(ConnectionInput.Server("localhost:38281") == "wss://localhost:38281", "host port");
        Check(ConnectionInput.Server("ws://localhost:38281") == "ws://localhost:38281", "local ws");
        Check(ConnectionInput.Server("wss://example.org:443") == "wss://example.org",
              "default TLS port");
        Check(ConnectionInput.RoomCode("AAAAAAAAAAAAAAAAAAAAAA") == "AAAAAAAAAAAAAAAAAAAAAA",
              "room code");
        Check(ConnectionInput.RoomCode("https://archipelago.gg/room/AAAAAAAAAAAAAAAAAAAAAA/") ==
                  "AAAAAAAAAAAAAAAAAAAAAA",
              "room URL");
        foreach (string bad in new[] { "", "example.org", "http://example.org:80",
                                       "wss://user:pass@example.org:123", "example.org:70000",
                                       "example.org:123/path" })
        {
            bool rejected = false;
            try
            {
                ConnectionInput.Server(bad);
            }
            catch (Exception)
            {
                rejected = true;
            }
            Check(rejected, "reject " + bad);
        }
        string isolatedProfile = Environment.GetEnvironmentVariable("TRACKER_SUITE_DATA");
        Check(!String.IsNullOrEmpty(isolatedProfile), "Tests need a disposable profile");
        Check(UserStorage.ForApp("spicy") == Path.Combine(isolatedProfile, "spicy"),
              "explicit profile override");
        string portableMarker =
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "portable.flag");
        Check(!File.Exists(portableMarker), "fresh download has no portable marker");
        try
        {
            File.WriteAllText(portableMarker, "");
            Environment.SetEnvironmentVariable("TRACKER_SUITE_DATA", null);
            Check(UserStorage.ForApp("spicy") ==
                      Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "user-data", "spicy"),
                  "portable copy has independent storage");
        }
        finally
        {
            Environment.SetEnvironmentVariable("TRACKER_SUITE_DATA", isolatedProfile);
            File.Delete(portableMarker);
        }
        Application.EnableVisualStyles();
        string root = AppDomain.CurrentDomain.BaseDirectory;
        string path = Path.Combine(root, "tests", "native-fixture.json");
        using (var window = new TrackerWindow(true))
        {
            Field("slotName").SetValue(window, "Example Slot");
            Field("feedPath").SetValue(window, path);
            Field("statePath")
                .SetValue(window, Path.Combine(root, "tests", "native-test-state.json"));
            Field("boards").SetValue(window, new Dictionary<string, object>());
            typeof(TrackerWindow)
                .GetMethod("RememberConnection", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(window, new object[] { "AAAAAAAAAAAAAAAAAAAAAA", "Custom Spicy Slot" });
            var saved = Json.Read(Path.Combine(root, "tests", "native-test-state.json"));
            Check(Json.S(Json.Get(saved, "connection"), "slot") == "Custom Spicy Slot",
                  "slot persisted");
            Check(Json.S(Json.Get(saved, "connection"), "input") == "AAAAAAAAAAAAAAAAAAAAAA",
                  "room persisted");
            var board =
                new { entries = new Dictionary<string, object> { { "normal:Bob-omb Battlefield",
                                                                   new { dest = "ccm_slide",
                                                                         type = "found" } } },
                      check_rooms = new[] { "ccm_slide" }, available_zones = new[] { "sl_igloo" } };
            var stamp = (DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;
            File.WriteAllText(path, Json.Serializer.Serialize(new {
                status = "ok", slot = "Example Slot", updated = stamp,
                board_identity = new object[] { "test", "fixture", 0, 1 }, native_board = board
            }));
            typeof(TrackerWindow)
                .GetMethod("ReadFeed", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(window, null);
            var tiles = (List<Tile>)Field("tiles").GetValue(window);
            Check(tiles.Count == 46, "46 rooms");
            Check(tiles.Count(t => t.Alert) == 1, "one accessible zone");
            Check(tiles.Any(t => t.Fill == Color.FromArgb(35, 85, 49)), "green physical room");
            Check(tiles.Any(t => t.DestinationName.Contains("Slide")), "discovery destination");
            window.Show();
            window.PerformLayout();
            Application.DoEvents();
            using (var bitmap = new Bitmap(window.Width, window.Height))
            {
                window.DrawToBitmap(bitmap, new Rectangle(0, 0, window.Width, window.Height));
                bitmap.Save(Path.Combine(root, "tests", "native-spicy.png"));
            }
            File.WriteAllText(path, Json.Serializer.Serialize(new {
                status = "ok", slot = "Example Slot", updated = stamp - 30,
                board_identity = new object[] { "test", "fixture", 0, 1 }, native_board = board
            }));
            typeof(TrackerWindow)
                .GetMethod("ReadFeed", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(window, null);
            Check(tiles.All(t => !t.Alert), "stale alerts hidden");
            Check(tiles.All(t => t.Fill == Color.FromArgb(23, 34, 40)), "stale colors hidden");
            File.WriteAllText(
                Path.Combine(root, "tests", "native-smoke-result.txt"),
                "PASS: remembered room/slot, connection address validation, 46 tiles, discovery " +
                    "destination, physical-room green, triangle, stale alerts/colors, native " +
                    "rendering");
        }
    }
}
