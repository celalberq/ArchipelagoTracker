using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using System.Drawing;

public class StockCombo
{
    public string[] items;
    public bool book;
}
public class StockDish
{
    public string name;
    public StockCombo[] combos;
}
public class StockCatalog
{
    public StockDish[] recipes;
    public Dictionary<string, object> ingredients;
}
public class KitchenAvailability
{
    public bool Known, Exact, Book, Kitchen;
    public HashSet<string> Owned = new HashSet<string>();
    public string Source = "Waiting for ingredient sync";
    public string Signature()
    {
        return Known + "|" + Exact + "|" + Book + "|" + Kitchen + "|" + Source + "|" +
               String.Join("|", Owned.OrderBy(x => x));
    }
    public static KitchenAvailability Resolve(CookingSync sync, object local, string slot,
                                              HashSet<string> supported, double now)
    {
        var a = new KitchenAvailability();
        if (sync == null || !sync.Authenticated)
            return a;
        byte[] bytes = Encoding.UTF8.GetBytes(slot);
        string shortSlot = Encoding.UTF8.GetString(bytes, 0, Math.Min(16, bytes.Length));
        double observed;
        double.TryParse(Wire.S(Wire.Get(local, "observed")), System.Globalization.NumberStyles.Any,
                        System.Globalization.CultureInfo.InvariantCulture, out observed);
        string seed = Wire.S(Wire.Get(local, "seed"));
        bool matched = Wire.Get(local, "ok") is bool && (bool)Wire.Get(local, "ok") && seed != "" &&
                       sync.Seed.StartsWith(seed, StringComparison.Ordinal) &&
                       Wire.S(Wire.Get(local, "slot")) == shortSlot && now - observed < 6.5;
        if (matched)
        {
            a.Exact = true;
            a.Known = true;
            a.Owned = new HashSet<string>(Wire.List(Wire.Get(local, "unlocked")).Select(Wire.S));
            a.Book = Object.Equals(Wire.Get(local, "cookbook"), true);
            a.Kitchen = Object.Equals(Wire.Get(local, "kitchen"), true);
            a.Source = "Dolphin live · matching game";
        }
        else
        {
            var owned = sync.ItemNames();
            a.Known = sync.ItemsSynced && sync.ItemMap.Count > 0;
            a.Owned = new HashSet<string>(owned.Where(supported.Contains));
            a.Book = owned.Contains("Cookbook");
            a.Kitchen = owned.Contains("Contact Lens");
            a.Source = a.Known ? "AP history estimate · shop pickups / delivery may differ"
                               : "Waiting for AP ingredient sync";
            if (Object.Equals(Wire.Get(local, "ok"), true))
                a.Source += " · Dolphin seed/slot mismatch or stale";
        }
        return a;
    }
}
sealed partial class CookingWindow
{
    StockCatalog stock;
    HashSet<string> supportedIngredients;
    CookingSync activeSync;
    object localKitchen;
    string activeSlot = "", kitchenSignature = "";
    Process kitchenReader;
    int kitchenGeneration;
    Label ingredientLabel;
    readonly System.Windows.Forms.Timer kitchenTimer =
        new System.Windows.Forms.Timer { Interval = 2000 };
    void LoadKitchen()
    {
        stock = Wire.Json.Deserialize<StockCatalog>(
            File.ReadAllText(Path.Combine(folder, "cooking-stock.json")));
        model.Stock = stock.recipes.ToDictionary(r => r.name);
        supportedIngredients = new HashSet<string>(stock.ingredients.Keys);
        kitchenTimer.Tick += (s, e) => RefreshKitchen();
    }
    void StartKitchen()
    {
        StopKitchen();
        int generation = kitchenGeneration;
        kitchenTimer.Start();
        try
        {
            string runtimeSettings = Path.Combine(AppPaths.UserFolder, "runtime-settings.json");
            var settings = File.Exists(runtimeSettings)
                               ? Wire.Json.Deserialize<Dictionary<string, object>>(
                                     File.ReadAllText(runtimeSettings))
                               : new Dictionary<string, object>();
            string python = DependencyPaths.Choose(this, "python", AppPaths.Root,
                                                   Wire.S(Wire.Get(settings, "python_path")));
            string apworld = DependencyPaths.Choose(this, "ttyd", AppPaths.Root,
                                                    Wire.S(Wire.Get(settings, "apworld_path")));
            settings["python_path"] = python;
            settings["apworld_path"] = apworld;
            File.WriteAllText(runtimeSettings, Wire.Json.Serialize(settings));
            var start = new ProcessStartInfo {
                FileName = python,
                Arguments =
                    "-B \"" + Path.Combine(AppPaths.Root, "runtime", "NativeKitchen.py") + "\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = folder
            };
            start.EnvironmentVariables["TTYD_APWORLD"] = apworld;
            start.EnvironmentVariables["TTYD_USER_DATA"] = AppPaths.UserFolder;
            kitchenReader = new Process { StartInfo = start };
            kitchenReader.OutputDataReceived += (s, e) =>
            {
                if (String.IsNullOrWhiteSpace(e.Data))
                    return;
                try
                {
                    var data = new System.Web.Script.Serialization.JavaScriptSerializer()
                                   .DeserializeObject(e.Data);
                    if (!IsDisposed && IsHandleCreated)
                        BeginInvoke(new Action(() =>
                                               {
                                                   if (generation != kitchenGeneration)
                                                       return;
                                                   localKitchen = data;
                                                   RefreshKitchen();
                                               }));
                }
                catch (Exception)
                {
                }
            };
            kitchenReader.ErrorDataReceived += (s, e) =>
            {};
            kitchenReader.Start();
            kitchenReader.BeginOutputReadLine();
            kitchenReader.BeginErrorReadLine();
        }
        catch (Exception)
        {
            localKitchen = null;
            RefreshKitchen();
        }
    }
    void StopKitchen()
    {
        kitchenGeneration++;
        kitchenTimer.Stop();
        localKitchen = null;
        if (kitchenReader != null)
        {
            try
            {
                if (!kitchenReader.HasExited)
                    kitchenReader.Kill();
            }
            catch (InvalidOperationException)
            {
            }
            kitchenReader.Dispose();
            kitchenReader = null;
        }
        activeSync = null;
        if (model != null)
            model.Availability = new KitchenAvailability();
        kitchenSignature = "";
    }
    void RefreshKitchen()
    {
        if (model == null || !model.LiveMode)
            return;
        var next =
            KitchenAvailability.Resolve(activeSync, localKitchen, activeSlot, supportedIngredients,
                                        (DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds);
        string signature = next.Signature();
        if (signature == kitchenSignature)
            return;
        kitchenSignature = signature;
        model.Availability = next;
        RenderCards();
    }
    void KitchenText()
    {
        if (ingredientLabel == null)
            return;
        var a = model.Availability;
        ingredientLabel.Text =
            !model.LiveMode
                ? "Connect to sync ingredients and highlight cookable recipes."
                : a.Source + " · Kitchen " + (a.Kitchen ? "open" : "not confirmed") +
                      " · Cookbook " + (a.Book ? "available" : "not confirmed") + "\nUnlocked: " +
                      (a.Owned.Count == 0 ? "none confirmed"
                                          : String.Join(" · ", a.Owned.OrderBy(x => x)));
    }
    static void KitchenSelfTest()
    {
        var empty = new CookingSync();
        empty.FinishItemSync();
        Assert(!empty.ItemsSynced, "unsolicited barrier must not confirm inventory");
        empty.ItemSyncPending = true;
        empty.FinishItemSync();
        Assert(empty.ItemsSynced && empty.Received.Count == 0,
               "Sync barrier confirms empty history");
        empty.Receive(Wire.Json.DeserializeObject("{\"index\":0,\"items\":[{\"item\":1}]}"));
        empty.ItemSyncPending = true;
        empty.FinishItemSync();
        Assert(empty.Received.Count == 1, "Sync barrier preserves received history");
        empty.Receive(Wire.Json.DeserializeObject("{\"index\":9,\"items\":[]}"));
        empty.FinishItemSync();
        Assert(empty.ItemsSynced && empty.Received.Count == 0, "empty resync clears stale items");
        var sync = new CookingSync { Authenticated = true, Seed = "test-seed" };
        sync.Package(new Dictionary<string, object> {
            { "data",
              new Dictionary<string, object> {
                  { "games",
                    new Dictionary<string, object> {
                        { CookingSync.Game,
                          new Dictionary<string, object> {
                              { "item_name_to_id",
                                new Dictionary<string, object> { { "Mushroom", 1 },
                                                                 { "Cookbook", 2 },
                                                                 { "Contact Lens", 3 } } }
                          } }
                    } }
              } }
        });
        Assert(sync.Receive(Wire.Json.DeserializeObject(
                   "{\"index\":0,\"items\":[{\"item\":1},{\"item\":3}]}")),
               "full item history");
        var supported = new HashSet<string> { "Mushroom" };
        var a = KitchenAvailability.Resolve(sync, null, "slot", supported, 100);
        Assert(a.Known && !a.Exact && a.Kitchen && !a.Book && a.Owned.Contains("Mushroom"),
               "AP availability");
        Assert(!sync.Receive(Wire.Json.DeserializeObject("{\"index\":9,\"items\":[{\"item\":2}]}")),
               "item gap resync");
        Assert(!KitchenAvailability.Resolve(sync, null, "slot", supported, 100).Known,
               "gap unknown");
        sync.Receive(
            Wire.Json.DeserializeObject("{\"index\":0,\"items\":[{\"item\":1},{\"item\":3}]}"));
        sync.Receive(Wire.Json.DeserializeObject("{\"index\":2,\"items\":[{\"item\":2}]}"));
        Assert(sync.ItemNames().Contains("Cookbook"), "incremental Cookbook");
        var local = Wire.Json.DeserializeObject(
            "{\"ok\":true,\"seed\":\"test-seed\",\"slot\":\"slot\",\"observed\":" +
            "100,\"unlocked\":[],\"cookbook\":false,\"kitchen\":false}");
        a = KitchenAvailability.Resolve(sync, local, "slot", supported, 101);
        Assert(a.Exact && !a.Kitchen && !a.Book && a.Owned.Count == 0,
               "Dolphin overrides AP delivery");
        Assert(!KitchenAvailability.Resolve(sync, local, "other-slot", supported, 101).Exact,
               "slot mismatch");
        Assert(!KitchenAvailability.Resolve(sync, local, "slot", supported, 108).Exact,
               "stale Dolphin");
        sync.Authenticated = false;
        Assert(!KitchenAvailability.Resolve(sync, local, "slot", supported, 101).Known,
               "disconnected unknown");
    }
}
