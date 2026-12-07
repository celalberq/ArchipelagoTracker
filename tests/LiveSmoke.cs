using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

class LiveSmoke
{
    static Action cleanup;
    static BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    static void Require(bool value, string message)
    {
        if (!value)
            throw new Exception(message);
    }
    [STAThread]
    static int Main()
    {
        System.Net.ServicePointManager.SecurityProtocol = System.Net.SecurityProtocolType.Tls12;
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        string report = Environment.GetEnvironmentVariable("SUITE_REPORT");
        try
        {
#if SPICY
            using (var window = new TrackerWindow(true))
            {
                var type = typeof(TrackerWindow);
                cleanup = () => type.GetMethod("StopRuntime", Flags).Invoke(window, null);
                type.GetField("connectionUrl", Flags)
                    .SetValue(window, Environment.GetEnvironmentVariable("SUITE_SERVER"));
                type.GetField("slotName", Flags)
                    .SetValue(window, Environment.GetEnvironmentVariable("SUITE_SLOT"));
                type.GetMethod("StartRuntime", Flags).Invoke(window, null);
                string feed = (string)type.GetField("feedPath", Flags).GetValue(window);
                DateTime deadline = DateTime.UtcNow.AddSeconds(220);
                bool connected = false;
                while (DateTime.UtcNow < deadline)
                {
                    Application.DoEvents();
                    if (File.Exists(feed))
                    {
                        var data = Json.Read(feed);
                        if (Json.S(data, "status") == "ok" &&
                            Json.Get(data, "native_board") != null)
                        {
                            type.GetMethod("ReadFeed", Flags).Invoke(window, null);
                            connected = true;
                            break;
                        }
                    }
                    Thread.Sleep(200);
                }
                Require(connected, File.Exists(feed) ? Json.S(Json.Read(feed), "message")
                                                     : "No Spicy runtime snapshot");
                var tiles = (List<Tile>)type.GetField("tiles", Flags).GetValue(window);
                Require(tiles.Count == 46, "Expected 46 display tiles");
                Require((bool)type.GetField("verified", Flags).GetValue(window),
                        "Live feed must be verified");
                window.Show();
                Application.DoEvents();
                using (var bitmap = new Bitmap(window.Width, window.Height))
                {
                    window.DrawToBitmap(bitmap, new Rectangle(0, 0, window.Width, window.Height));
                    bitmap.Save(report + ".png");
                }
                type.GetMethod("StopRuntime", Flags).Invoke(window, null);
                window.Close();
                File.WriteAllText(report, "PASS: live Spicy connection, UT snapshot, verified " +
                                          "board, 46 room tiles, runtime shutdown");
            }
#else
            using (var window = new CookingWindow())
            {
                window.Show();
                Application.DoEvents();
                var type = typeof(CookingWindow);
                cleanup = () =>
                {
                    type.GetMethod("StopConnection", Flags).Invoke(window, null);
                    type.GetMethod("StopKitchen", Flags).Invoke(window, null);
                };
                type.GetMethod("BeginConnection", Flags)
                    .Invoke(window,
                            new object[] { Environment.GetEnvironmentVariable("SUITE_SERVER"),
                                           Environment.GetEnvironmentVariable("SUITE_SLOT"), "" });
                DateTime deadline = DateTime.UtcNow.AddSeconds(90);
                CookingSync sync = null;
                string previousStatus = "";
                while (DateTime.UtcNow < deadline)
                {
                    Application.DoEvents();
                    string currentStatus =
                        ((Label)type.GetField("connectionLabel", Flags).GetValue(window)).Text;
                    if (currentStatus != previousStatus)
                    {
                        File.AppendAllText(report + ".status", currentStatus + Environment.NewLine);
                        previousStatus = currentStatus;
                    }
                    sync = (CookingSync)type.GetField("activeSync", Flags).GetValue(window);
                    if (sync != null && sync.Authenticated && sync.ItemsSynced &&
                        sync.Locations.Count > 0)
                        break;
                    Thread.Sleep(100);
                }
                Require(sync != null && sync.Authenticated && sync.ItemsSynced &&
                            sync.Locations.Count > 0,
                        "TTYD timeout: " +
                            ((Label)type.GetField("connectionLabel", Flags).GetValue(window)).Text);
                var model = (CookingModel)type.GetField("model", Flags).GetValue(window);
                Require(model.LiveMode && model.LiveLocationsKnown, "TTYD UI must show live mode");
                Require(model.ServerChecks.SetEquals(sync.Completed()),
                        "Displayed cooking completion must match server");
                using (var bitmap = new Bitmap(window.Width, window.Height))
                {
                    window.DrawToBitmap(bitmap, new Rectangle(0, 0, window.Width, window.Height));
                    bitmap.Save(report + ".png");
                }
                string result = "PASS: live TTYD authentication, full item history, datapackage, " +
                                "cooking check sync; " +
                                "eligible cooking checks=" + model.EligibleCooking.Count +
                                "; completed=" + model.ServerChecks.Count + "; " +
                                model.Availability.Source;
                type.GetMethod("StopConnection", Flags).Invoke(window, null);
                type.GetMethod("StopKitchen", Flags).Invoke(window, null);
                window.Close();
                File.WriteAllText(report, result);
            }
#endif
            return 0;
        }
        catch (Exception error)
        {
            File.WriteAllText(report, "FAIL: " + error);
            return 1;
        }
        finally
        {
            if (cleanup != null)
                cleanup();
        }
    }
}
