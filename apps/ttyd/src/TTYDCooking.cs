using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Printing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

#region Paths

static class AppPaths
{

    public static readonly string Root = AppDomain.CurrentDomain.BaseDirectory;
    public static readonly string Folder = Path.Combine(Root, "data", "ttyd");
    public static readonly string UserFolder = UserStorage.ForApp("ttyd");
}

#endregion

#region Data types(loaded from JSON)

public class Recipe
{
    public string[] ingredients;
    public string[] versions;
    public bool cookbook;
    public bool rule;
}

public class Dish
{
    public string name;
    public string apName;
    public string[] entries;
    public Recipe[] recipes;
    public bool mystery;
    public bool ap;
}

public class ProgressBackup
{
    public string format;
    public Dictionary<string, bool> checks;
}

#endregion

#region Model(all the cooking logic, no UI)

public class CookingModel
{
    public const string Format = "ttyd-cooking-checks-v1";

    public Dish[] Data;
    public Dictionary<string, bool> Checks = new Dictionary<string, bool>();

    public Dictionary<string, StockDish> Stock = new Dictionary<string, StockDish>();
    public KitchenAvailability Availability = new KitchenAvailability();
    public bool LiveLocationsKnown;
    public HashSet<string> EligibleCooking = new HashSet<string>();
    public bool LiveMode;
    public HashSet<string> ServerChecks = new HashSet<string>();

    public string Version = "us";
    public string Scope = "ap";
    public string Query = "";
    public string Ingredient = "";
    public string Completion = "all";
    public bool Cookbook = true;

    public Dish QueuedDish;
    string queueVersion = "";

    public CookingModel(string file)
    {
        Data = new JavaScriptSerializer().Deserialize<Dish[]>(File.ReadAllText(file));
    }

    public static string Old(string text)
    {
        return text == "Mushroom" ? text : text.Replace("Mushroom", "Shroom");
    }

    public static string Norm(string text)
    {
        return text.ToLowerInvariant()
            .Replace("mushroom", "shroom")
            .Replace("inky pasta", "ink pasta")
            .Replace('\u2019', '\'');
    }

    public string Display(string text)
    {
        return Version == "switch" ? text : Old(text);
    }

    public bool UsesLiveData(Dish d)
    {
        return LiveMode && Version == "us" && d.ap;
    }

    public bool Done(Dish d)
    {
        if (UsesLiveData(d))
            return ServerChecks.Contains(d.apName);

        bool value;
        return Checks.TryGetValue(Version + ":" + d.name, out value) && value;
    }

    public int Number(Dish d)
    {
        if (d.entries.Length == 0)
            return 999;

        int index = (Version == "switch" && d.entries.Length > 1) ? 1 : 0;
        return int.Parse(d.entries[index]);
    }

    public IEnumerable<Recipe> Valid(Dish d)
    {
        return d.recipes.Where(r => r.versions.Contains(Version));
    }

    public Dish[] Base()
    {
        return Data.Where(d => !IsDisabledInRoom(d))
            .Where(d => Valid(d).Any() && InScope(d))
            .OrderBy(Number)
            .ThenBy(d => d.name)
            .ToArray();
    }

    bool IsDisabledInRoom(Dish d)
    {
        return LiveMode && Version == "us" && LiveLocationsKnown && d.ap &&
               !EligibleCooking.Contains(d.apName);
    }

    bool InScope(Dish d)
    {
        if (Scope == "all")
            return true;
        if (Scope == "ap")
            return d.ap;
        return d.entries.Length > 0;
    }

    public Recipe[] Alternatives(Dish d)
    {
        if (UsesLiveData(d) && Stock.ContainsKey(d.apName))
        {

            return Stock[d.apName]
                .combos
                .Where(c => Ingredient == "" || c.items.Any(item => Norm(item) == Norm(Ingredient)))
                .Select(c => new Recipe { ingredients = c.items, cookbook = c.book,
                                          versions = new[] { "us" } })
                .ToArray();
        }

        return Valid(d)
            .Where(r => (Cookbook || !r.cookbook) &&
                        (Ingredient == "" || r.ingredients.Contains(Ingredient)))
            .ToArray();
    }

    public Dish[] Visible()
    {
        return Base()
            .Where(d => MatchesCompletion(d))
            .Where(d => Alternatives(d).Length > 0)
            .Where(d => MatchesSearch(d))
            .ToArray();
    }

    bool MatchesCompletion(Dish d)
    {
        if (Completion == "todo" && Done(d))
            return false;
        if (Completion == "done" && !Done(d))
            return false;
        return true;
    }

    bool MatchesSearch(Dish d)
    {
        string query = Query.Trim();
        if (query == "")
            return true;

        string haystack = d.name + " " + d.apName + " " +
                          String.Join(" ", Alternatives(d).SelectMany(r => r.ingredients));
        return Norm(haystack).Contains(Norm(query));
    }

    public bool Ready(Dish d)
    {
        return UsesLiveData(d) && (!LiveLocationsKnown || EligibleCooking.Contains(d.apName)) &&
               !Done(d) && Availability.Known && Availability.Kitchen &&
               Stock.ContainsKey(d.apName) &&
               Stock[d.apName].combos.Any(
                   c => (!c.book || Availability.Book) &&
                        c.items.All(item => Availability.Owned.Contains(item)));
    }

    public string Readiness(Dish d)
    {
        if (!UsesLiveData(d))
            return "";
        if (Done(d))
            return "Done · AP check collected";
        if (!Availability.Known)
            return "Waiting for ingredient sync";
        if (Ready(d))
            return Availability.Exact ? "Ready to cook" : "Likely ready · AP history estimate";
        if (!Availability.Kitchen)
            return "Give the Contact Lens to Zess T. to unlock cooking";
        if (!Stock.ContainsKey(d.apName))
            return "Stock recipe unavailable";

        var closest = Stock[d.apName]
                          .combos
                          .OrderBy(c => c.items.Count(item => !Availability.Owned.Contains(item)) +
                                        (c.book && !Availability.Book ? 1 : 0))
                          .First();

        var missing = closest.items.Where(item => !Availability.Owned.Contains(item)).ToList();
        if (closest.book && !Availability.Book)
            missing.Add("Cookbook delivered");

        return "Needs " + String.Join(", ", missing);
    }

    public IEnumerable<string[]> QueueCombinations(Dish dish)
    {
        if (LiveMode && Stock.ContainsKey(dish.apName))
        {
            return Stock[dish.apName]
                .combos
                .Where(c => (!c.book || Availability.Book) &&
                            c.items.All(item => Availability.Owned.Contains(item)))
                .Select(c => c.items);
        }

        return Valid(dish).Where(r => Cookbook || !r.cookbook).Select(r => r.ingredients);
    }

    public string QueueSummary(Dish dish)
    {
        if (UsesLiveData(dish) && !Ready(dish))
            return "Queued check · " + Display(dish.name) + "\n" + Readiness(dish);
        var options =
            QueueCombinations(dish).Select(items => String.Join(" + ", items.Select(Display)));
        return "Current check · " + Display(dish.name) + "\n" + String.Join(" OR ", options);
    }

    public Dish UpdateQueue()
    {
        if (queueVersion != Version)
        {
            QueuedDish = null;
            queueVersion = Version;
        }

        if (QueuedDish != null && Done(QueuedDish))
            QueuedDish = null;

        if (QueuedDish == null)
        {
            QueuedDish =
                Data.Where(d => d.ap && Valid(d).Any() && !Done(d))
                    .OrderBy(Number)
                    .FirstOrDefault(d => LiveMode ? Ready(d)
                                                  : Valid(d).Any(r => Cookbook || !r.cookbook));
        }

        return QueuedDish;
    }

    public Color CardColor(Dish d, bool dark)
    {
        if (Done(d))
            return Color.Black;

        if (Ready(d))
            return dark ? Color.FromArgb(35, 85, 49) : Color.FromArgb(202, 239, 194);

        return dark ? Color.FromArgb(102, 35, 40) : Color.FromArgb(255, 209, 209);
    }

    public string Tag(Recipe r)
    {
        string text;
        if (r.cookbook)
            text = "Cookbook required";
        else if (r.rule)
            text = "Failed recipe rule; two-ingredient attempts require Cookbook";
        else
            text = "Single ingredient · no Cookbook needed";

        if (r.versions.Length < 3)
            text += " · " + String.Join(" / ", r.versions.Select(v => VersionName(v)));

        return text;
    }

    static string VersionName(string version)
    {
        if (version == "us")
            return "GC international";
        if (version == "jp")
            return "GC Japanese";
        return "Switch";
    }

    public string Notes(Dish d)
    {
        string text = "";

        if (d.name == "Space Food")
        {
            text += "Documented examples: Dried Bouquet + Cake Mix, Coconut, Dried Shroom, Fresh " +
                    "Pasta, " +
                    "Fruit Parfait, Life Shroom, Mystic Egg, Super Shroom, or Whacka Bump. " +
                    "Use one of these as the second ingredient. The rule above covers further " +
                    "alternatives; " +
                    "these examples are not the complete expansion.\n\n";
        }

        if (d.mystery)
            text += "Mystery can also produce this result at random, but can fail. Use a listed " +
                    "combination for a " +
                    "predictable result.";

        return text;
    }

    public void Import(string text)
    {
        var backup = new JavaScriptSerializer().Deserialize<ProgressBackup>(text);
        if (backup == null || backup.format != Format || backup.checks == null)
            throw new Exception("Choose an exported TTYD progress JSON file.");

        var allowed = new HashSet<string>(
            Data.SelectMany(d => new[] { "us:" + d.name, "jp:" + d.name, "switch:" + d.name }));
        if (backup.checks.Keys.Any(key => !allowed.Contains(key)))
            throw new Exception("Backup contains an unknown recipe or version.");

        Checks = backup.checks;
    }

    public string Export(bool live = false)
    {
        var output = new Dictionary<string, bool>(Checks);

        if (live && LiveMode)
        {
            foreach (var dish in Data.Where(x => x.ap))
                output["us:" + dish.name] = ServerChecks.Contains(dish.apName);
        }

        return new JavaScriptSerializer().Serialize(
            new ProgressBackup { format = Format, checks = output });
    }
}

#endregion

#region Progress bar control

sealed class CookingProgress : Control
{
    public double Ratio;
    public Color FillColor = Color.FromArgb(246, 212, 201);

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);

        using (var brush = new SolidBrush(FillColor))
            e.Graphics.FillRectangle(brush, 0, 0, (int)(Width * Ratio), Height);

        using (var pen = new Pen(Color.FromArgb(217, 211, 198)))
            e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);

        TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(18, 0, Width - 36, Height),
                              ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

#endregion

#region Main window

sealed partial class CookingWindow : Form
{

    readonly string folder = AppPaths.Folder;

    Color red = Color.FromArgb(170, 41, 39);
    Color paper = Color.FromArgb(244, 240, 230);
    Color line = Color.FromArgb(217, 211, 198);
    Color surface = Color.White;

    readonly Font normal = new Font("Segoe UI", 10);
    readonly Font small = new Font("Segoe UI", 9);
    readonly Font title = new Font("Segoe UI", 27, FontStyle.Bold);
    readonly Font heading = new Font("Segoe UI", 14, FontStyle.Bold);
    readonly Font bold = new Font("Segoe UI", 11, FontStyle.Bold);

    readonly Panel scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
    readonly FlowLayoutPanel body =
        new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false,
                              AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                              Padding = new Padding(24) };

    readonly TextBox search = new TextBox();
    readonly ComboBox version = SelectBox();
    readonly ComboBox scope = SelectBox();
    readonly ComboBox ingredient = SelectBox();
    readonly ComboBox completion = SelectBox();
    readonly ComboBox book = SelectBox();

    CookingProgress progress;
    Label summary;
    Label status;
    Label queueLabel;
    TableLayoutPanel cards;

    CookingModel model;
    string savePath;
    bool building;
    int layoutWidth;
    readonly System.Windows.Forms.Timer resizeTimer =
        new System.Windows.Forms.Timer { Interval = 180 };

    static ComboBox SelectBox()
    {
        var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList,
                                 FlatStyle = FlatStyle.Flat, DrawMode = DrawMode.OwnerDrawFixed };

        box.DrawItem += (sender, e) =>
        {
            using (var brush = new SolidBrush(box.BackColor))
                e.Graphics.FillRectangle(brush, e.Bounds);

            if (e.Index >= 0)
            {
                TextRenderer.DrawText(e.Graphics, Convert.ToString(box.Items[e.Index]), box.Font,
                                      e.Bounds, box.ForeColor,
                                      TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                                          TextFormatFlags.NoPrefix);
            }

            if ((e.State & DrawItemState.Focus) != 0)
                e.DrawFocusRectangle();
        };

        return box;
    }

    public CookingWindow()
    {
        LoadPreferences();
        ApplyPalette();

        Text = "TTYD Cooking";
        Size = new Size(1180, 900);
        MinimumSize = new Size(560, 550);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = paper;
        Font = normal;
        ForeColor = preferences.dark ? Color.FromArgb(232, 237, 242) : Color.FromArgb(34, 35, 42);

        try
        {
            Icon = new Icon(Path.Combine(folder, "app-icon.ico"));
        }
        catch
        {
        }

        model = new CookingModel(Path.Combine(folder, "recipes.json"));
        LoadKitchen();

        savePath = Path.Combine(AppPaths.UserFolder, "progress.json");
        string loadError = "";
        if (File.Exists(savePath))
        {
            try
            {
                model.Import(File.ReadAllText(savePath));
            }
            catch
            {

                loadError = "Saved progress could not be read; your original file is preserved. " +
                            "Import a backup to recover it.";
                savePath = Path.Combine(AppPaths.UserFolder, "progress-recovered.json");
            }
        }

        version.Items.AddRange(new object[] { "GameCube international / Archipelago",
                                              "GameCube Japanese", "Nintendo Switch remake" });
        version.SelectedIndex = 0;

        scope.Items.AddRange(new object[] { "Archipelago cooking checks (57)",
                                            "All journal recipes",
                                            "All cooking outputs, including items" });
        scope.SelectedIndex = 0;

        ingredient.Items.Add("Any ingredient");
        var allIngredients = model.Data.SelectMany(d => d.recipes)
                                 .Where(r => !r.rule)
                                 .SelectMany(r => r.ingredients)
                                 .Distinct()
                                 .OrderBy(name => name);
        foreach (var item in allIngredients)
        {
            string oldName = CookingModel.Old(item);
            ingredient.Items.Add(oldName != item ? item + " / " + oldName : item);
        }
        ingredient.SelectedIndex = 0;

        completion.Items.AddRange(new object[] { "All", "Still to cook", "Completed" });
        completion.SelectedIndex = 0;

        book.Items.AddRange(
            new object[] { "Cookbook available", "Before Cookbook (one-ingredient only)" });
        book.SelectedIndex = 0;

        scroll.Controls.Add(body);
        Controls.Add(scroll);
        Build();
        status.Text = loadError;

        search.TextChanged += (s, e) => Filter();
        foreach (var combo in new[] { version, scope, ingredient, completion, book })
            combo.SelectedIndexChanged += (s, e) => Filter();

        resizeTimer.Tick += (s, e) =>
        {
            resizeTimer.Stop();
            if (Math.Abs(layoutWidth - ContentWidth()) > 8)
                Build();
        };
        Resize += (s, e) =>
        {
            resizeTimer.Stop();
            resizeTimer.Start();
        };

        FormClosed += (s, e) =>
        {
            StopConnection();
            resizeTimer.Dispose();
        };
    }

    int ContentWidth()
    {
        return Math.Max(470, Math.Min(1150, scroll.ClientSize.Width - 65));
    }

    Label Label(string text, int width, Font font, Color color)
    {

        bool softenForDark = preferences.dark && color != red && color != ForeColor;

        return new Label { Text = text,
                           Font = font,
                           ForeColor = softenForDark ? Color.FromArgb(178, 191, 204) : color,
                           AutoSize = true,
                           MaximumSize = new Size(width, 0),
                           Margin = new Padding(0, 0, 0, 8),
                           UseMnemonic = false };
    }

    Button Button(string text, Action click)
    {
        var button = new Button {
            Text = text,         AutoSize = true,          FlatStyle = FlatStyle.Flat,
            BackColor = surface, Padding = new Padding(6), Margin = new Padding(0, 0, 10, 0)
        };
        button.FlatAppearance.BorderColor = Color.FromArgb(182, 179, 170);
        button.Click += (s, e) => click();
        return button;
    }

    void Build()
    {
        building = true;
        int scrollY = scroll.VerticalScroll.Value;
        layoutWidth = ContentWidth();
        body.SuspendLayout();

        foreach (Control filterControl in new Control[] { search, version, scope, ingredient,
                                                          completion, book })
        {
            if (filterControl.Parent != null)
                filterControl.Parent.Controls.Remove(filterControl);
        }

        var oldControls = body.Controls.Cast<Control>().ToArray();
        body.Controls.Clear();
        foreach (var oldControl in oldControls)
            oldControl.Dispose();
        body.Width = layoutWidth + 48;

        AddHeader();
        AddProgressBar();
        AddFilterPanel();

        summary = Label("", layoutWidth, small, Color.DimGray);
        body.Controls.Add(summary);

        queueLabel = Label("", layoutWidth, heading, ForeColor);
        queueLabel.Padding = new Padding(12);
        body.Controls.Add(queueLabel);

        AddActionButtons();

        connectionLabel = Label(connectionStatus, layoutWidth, small, red);
        body.Controls.Add(connectionLabel);

        ingredientLabel = Label("", layoutWidth, small, ForeColor);
        body.Controls.Add(ingredientLabel);

        status = Label("", layoutWidth, small, red);
        body.Controls.Add(status);

        body.Controls.Add(Button("Read this before cooking in Archipelago", Reference));

        AddCardsTable();
        AddSourcesFooter();

        building = false;
        RenderCards();
        body.ResumeLayout();
        scroll.AutoScrollPosition = new Point(0, scrollY);
    }

    void AddHeader()
    {
        body.Controls.Add(Label("PAPER MARIO · THE THOUSAND-YEAR DOOR", layoutWidth, bold, red));
        body.Controls.Add(Label("The cooking checklist.", layoutWidth, title, ForeColor));
        body.Controls.Add(Label(
            "Find a dish. Compare its ingredient combinations. Finish your remaining cooking " +
                "checks — one recipe at a time.",
            layoutWidth, normal, Color.FromArgb(85, 85, 85)));
    }

    void AddProgressBar()
    {
        progress =
            new CookingProgress { Font = heading, ForeColor = red,
                                  FillColor = preferences.dark ? Color.FromArgb(74, 45, 50)
                                                               : Color.FromArgb(246, 212, 201) };
        progress.BackColor = surface;
        progress.AutoSize = false;
        progress.Width = layoutWidth;
        progress.Height = 60;
        progress.Padding = new Padding(15);
        progress.Margin = new Padding(0, 15, 0, 20);
        body.Controls.Add(progress);
    }

    void AddFilterPanel()
    {
        var filterTable = new TableLayoutPanel { Width = layoutWidth,
                                                 AutoSize = true,
                                                 MinimumSize = new Size(layoutWidth, 0),
                                                 ColumnCount = layoutWidth < 720 ? 1 : 3,
                                                 BackColor = surface,
                                                 Padding = new Padding(16),
                                                 Margin = new Padding(0, 0, 0, 16) };
        for (int column = 0; column < filterTable.ColumnCount; column++)
            filterTable.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 100f / filterTable.ColumnCount));

        string[] captions = { "Search dish or ingredient", "Game version", "Show",
                              "Ingredient filter",         "Completion",   "Cookbook access" };
        Control[] inputs = { search, version, scope, ingredient, completion, book };

        for (int i = 0; i < inputs.Length; i++)
        {
            var group = new Panel { Dock = DockStyle.Fill, Height = 70, Margin = new Padding(5) };

            var caption = Label(captions[i], 450, small, ForeColor);
            caption.Dock = DockStyle.Top;

            inputs[i].Dock = DockStyle.Bottom;
            inputs[i].Font = normal;
            inputs[i].ForeColor = ForeColor;
            inputs[i].BackColor = surface;

            group.Controls.Add(inputs[i]);
            group.Controls.Add(caption);
            filterTable.Controls.Add(group, i % filterTable.ColumnCount,
                                     i / filterTable.ColumnCount);
        }

        body.Controls.Add(filterTable);
    }

    void AddActionButtons()
    {
        var actions = new FlowLayoutPanel { Width = layoutWidth, AutoSize = true,
                                            Margin = new Padding(0, 4, 0, 12) };

        actions.Controls.Add(Button("Connect", ConnectRoom));
        actions.Controls.Add(Button("Manual mode", ManualMode));
        actions.Controls.Add(Button(preferences.dark ? "Light mode" : "Dark mode", ToggleTheme));
        actions.Controls.Add(Button("Export progress", Export));
        actions.Controls.Add(Button("Import progress", Import));
        actions.Controls.Add(Button("Print / PDF", Print));
        actions.Controls.Add(Button("Reset this version", Reset));

        body.Controls.Add(actions);
    }

    void AddCardsTable()
    {
        cards = new TableLayoutPanel { Width = layoutWidth, MinimumSize = new Size(layoutWidth, 0),
                                       AutoSize = true, ColumnCount = layoutWidth < 720 ? 1 : 2,
                                       Margin = new Padding(0, 16, 0, 20) };
        for (int column = 0; column < cards.ColumnCount; column++)
            cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / cards.ColumnCount));

        body.Controls.Add(cards);
    }

    void AddSourcesFooter()
    {
        body.Controls.Add(
            Label("Sources & coverage · verified 20 October 2026", layoutWidth, bold, ForeColor));
        body.Controls.Add(
            Label("269 listed table rows across 86 cooking outputs, including regional " +
                  "alternatives, item " +
                      "conversions and two general rules. " +
                      "The GameCube journal has 57 entries; Switch adds Hottest Dog for 58. " +
                      "Search accepts both Mushroom and Shroom names. " +
                      "Ingredient filtering shows matching alternatives; clear it to see all " +
                      "combinations.",
                  layoutWidth, small, Color.DimGray));
        body.Controls.Add(Button("Sources and cooking reference", Reference));
    }

    void Filter()
    {
        if (building)
            return;

        string[] versionKeys = { "us", "jp", "switch" };
        string[] scopeKeys = { "ap", "journal", "all" };
        string[] completionKeys = { "all", "todo", "done" };

        model.Version = versionKeys[version.SelectedIndex];
        model.Scope = scopeKeys[scope.SelectedIndex];
        model.Query = search.Text;

        model.Ingredient = ingredient.SelectedIndex == 0
                               ? ""
                               : ingredient.Text.Split(new[] { " / " }, StringSplitOptions.None)[0];

        model.Completion = completionKeys[completion.SelectedIndex];
        model.Cookbook = book.SelectedIndex == 0;

        RenderCards();
    }

    void RenderCards()
    {
        book.Enabled = !(model.LiveMode && model.Version == "us");
        KitchenText();

        int scrollY = scroll.VerticalScroll.Value;
        body.SuspendLayout();
        cards.SuspendLayout();

        var oldCards = cards.Controls.Cast<Control>().ToArray();
        cards.Controls.Clear();
        foreach (var oldCard in oldCards)
            oldCard.Dispose();
        cards.RowStyles.Clear();

        var queued = model.UpdateQueue();
        if (queued == null)
        {
            queueLabel.Text = "Queue · no available cooking checks";
            queueLabel.BackColor = surface;
        }
        else
        {
            queueLabel.Text = model.QueueSummary(queued);
            queueLabel.BackColor = model.CardColor(queued, preferences.dark);
        }

        var all = model.Base();
        var visible = model.Visible();
        int doneCount = all.Count(dish => model.Done(dish));
        string percent = all.Length == 0 ? "0" : (100.0 * doneCount / all.Length).ToString("F1");

        progress.Text = (model.Scope == "ap" ? "Cooking checks" : "Cooking outputs") + " · " +
                        doneCount + " / " + all.Length + " · " + percent + "%";
        progress.Ratio = all.Length == 0 ? 0 : (double)doneCount / all.Length;
        progress.Invalidate();

        summary.Text = visible.Length + " of " + all.Length + " outputs shown";

        for (int i = 0; i < visible.Length; i++)
            cards.Controls.Add(Card(visible[i]), i % cards.ColumnCount, i / cards.ColumnCount);

        if (visible.Length == 0)
            cards.Controls.Add(Label("No recipes match. Clear a filter or change Cookbook access.",
                                     layoutWidth - 20, normal, ForeColor));

        cards.ResumeLayout();
        body.ResumeLayout();
        scroll.AutoScrollPosition = new Point(0, scrollY);
    }

    Control Card(Dish dish)
    {
        int width = layoutWidth / cards.ColumnCount - 16;
        int textWidth = width - 40;

        var panel = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown,
                                          WrapContents = false,
                                          AutoSize = true,
                                          AutoSizeMode = AutoSizeMode.GrowAndShrink,
                                          Width = width,
                                          MinimumSize = new Size(width, 0),
                                          Padding = new Padding(18),
                                          Margin = new Padding(0, 0, 16, 16),
                                          BackColor = model.CardColor(dish, preferences.dark),
                                          BorderStyle = BorderStyle.FixedSingle };

        string numberText = model.Number(dish) != 999 ? "    #" + model.Number(dish) : "    ITEM";
        var check = new CheckBox { Text = model.Display(dish.name) + numberText,
                                   Checked = model.Done(dish),
                                   Font = heading,
                                   AutoSize = true,
                                   MaximumSize = new Size(textWidth, 0),
                                   Margin = new Padding(0, 0, 0, 5),
                                   UseMnemonic = false };

        check.AutoCheck = !model.UsesLiveData(dish);
        check.AccessibleDescription =
            check.AutoCheck ? "Manual completion" : "Read-only completion synced from Archipelago";

        check.CheckedChanged += (s, e) =>
        {
            model.Checks[model.Version + ":" + dish.name] = check.Checked;
            Save();
            BeginInvoke(new Action(RenderCards));
        };
        panel.Controls.Add(check);

        string ready = model.Readiness(dish);
        if (ready != "")
            panel.Controls.Add(Label(ready, textWidth, bold, ForeColor));

        var alternatives = model.Alternatives(dish);

        string countText;
        if (alternatives.Any(r => r.rule))
            countText = "rule";
        else if (alternatives.Length == 1)
            countText = "combination";
        else
            countText = "combinations";

        string meta = (dish.ap ? "AP cooking check" : "Other cooking output") + " · " +
                      alternatives.Length + " " + countText;
        if (dish.ap && model.Display(dish.name) != dish.apName)
            meta += " · AP: " + dish.apName;
        panel.Controls.Add(Label(meta, textWidth, small, Color.FromArgb(106, 100, 92)));

        foreach (var recipe in alternatives)
        {
            var ingredientsLabel =
                Label(String.Join("  +  ", recipe.ingredients.Select(item => model.Display(item))),
                      textWidth, normal, ForeColor);
            ingredientsLabel.Margin = new Padding(0, 10, 0, 3);
            panel.Controls.Add(ingredientsLabel);

            panel.Controls.Add(
                Label(model.Tag(recipe), textWidth, small, Color.FromArgb(112, 90, 66)));
        }

        string notes = model.Notes(dish);
        if (notes != "")
            panel.Controls.Add(Label(notes, textWidth, small, Color.FromArgb(104, 88, 69)));

        if (model.Done(dish))
        {
            foreach (Control child in panel.Controls)
                child.ForeColor = Color.FromArgb(100, 100, 100);
        }

        return panel;
    }

    void Save()
    {
        try
        {
            string temp = savePath + ".tmp";
            File.WriteAllText(temp, model.Export());

            if (File.Exists(savePath))
                File.Replace(temp, savePath, null);
            else
                File.Move(temp, savePath);

            status.Text = "Saved on this computer.";
        }
        catch (Exception ex)
        {
            status.Text =
                "Could not save: " + ex.Message + " Use Export progress to keep your checklist.";
        }
    }

    void Export()
    {
        using (var dialog = new SaveFileDialog { Filter = "JSON progress (*.json)|*.json",
                                                 FileName = "ttyd-cooking-progress.json" })
        {
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return;

            try
            {
                File.WriteAllText(dialog.FileName, model.Export(true));
                status.Text = "Progress exported.";
            }
            catch (Exception ex)
            {
                status.Text = "Could not export: " + ex.Message;
            }
        }
    }

    void Import()
    {
        using (var dialog = new OpenFileDialog { Filter = "JSON progress (*.json)|*.json" })
        {
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return;

            try
            {
                if (new FileInfo(dialog.FileName).Length > 1000000)
                    throw new Exception("File is too large.");

                string content = File.ReadAllText(dialog.FileName);

                var probe = new CookingModel(Path.Combine(folder, "recipes.json"));
                probe.Import(content);

                if (MessageBox.Show(this, "Replace your current checklist with this backup?",
                                    "Import progress", MessageBoxButtons.YesNo) != DialogResult.Yes)
                    return;

                model.Checks = probe.Checks;
                Save();
                RenderCards();
            }
            catch (Exception ex)
            {
                status.Text = "Could not import: " + ex.Message;
            }
        }
    }

    void Reset()
    {
        if (model.LiveMode)
        {
            MessageBox.Show(this,
                            "Live checkmarks come from your room. Choose Manual mode to reset " +
                            "your manual checklist.",
                            "Live cooking checks");
            return;
        }

        if (MessageBox.Show(this, "Clear all completion marks for the selected version?",
                            "Reset this version", MessageBoxButtons.YesNo) != DialogResult.Yes)
            return;

        string prefix = model.Version + ":";
        var keysToRemove =
            model.Checks.Keys.Where(key => key.StartsWith(prefix, StringComparison.Ordinal))
                .ToArray();
        foreach (var key in keysToRemove)
            model.Checks.Remove(key);

        Save();
        RenderCards();
    }

    void Reference()
    {
        using (var dialog =
                   new Form { Text = "Cooking in Archipelago · sources and coverage",
                              Size = new Size(800, 700),
                              StartPosition = FormStartPosition.CenterParent, BackColor = paper })
        {
            var text =
                new RichTextBox { Dock = DockStyle.Fill,
                                  ReadOnly = true,
                                  BackColor = paper,
                                  BorderStyle = BorderStyle.None,
                                  Font = normal,
                                  ForeColor = ForeColor,
                                  Text = File.ReadAllText(Path.Combine(folder, "reference.txt")),
                                  DetectUrls = true };
            text.LinkClicked += (s, e) =>
            { System.Diagnostics.Process.Start(e.LinkText); };

            dialog.Controls.Add(text);
            dialog.ShowDialog(this);
        }
    }

    void Print()
    {

        var lines = new List<string> { "TTYD · The cooking checklist", progress.Text, "" };

        foreach (var dish in model.Visible())
        {
            string number = model.Number(dish) != 999 ? " #" + model.Number(dish) : "";
            lines.Add((model.Done(dish) ? "[X] " : "[ ] ") + model.Display(dish.name) + number);

            foreach (var recipe in model.Alternatives(dish))
            {
                lines.Add(
                    String.Join(" + ", recipe.ingredients.Select(item => model.Display(item))));
                lines.Add(model.Tag(recipe));
            }

            if (model.Notes(dish) != "")
                lines.Add(model.Notes(dish));

            lines.Add("");
        }

        using (var document = new PrintDocument()) using (
            var dialog = new PrintDialog { Document = document, UseEXDialog = true })
        {
            document.DocumentName = "TTYD cooking checklist";

            int index = 0;
            string remaining = null;

            document.BeginPrint += (s, e) =>
            {
                index = 0;
                remaining = null;
            };

            document.PrintPage += (s, e) =>
            {
                float y = e.MarginBounds.Top;
                float lineHeight = normal.GetHeight(e.Graphics) + 4;

                while (index < lines.Count)
                {
                    string text = remaining ?? lines[index];

                    if (text.Length == 0)
                    {
                        index++;
                        y += lineHeight;
                        continue;
                    }

                    var area =
                        new SizeF(e.MarginBounds.Width, Math.Max(0, e.MarginBounds.Bottom - y));
                    if (area.Height < lineHeight)
                        break;

                    int chars, rows;
                    var format = new StringFormat(StringFormatFlags.LineLimit);
                    e.Graphics.MeasureString(text, normal, area, format, out chars, out rows);
                    if (chars == 0)
                        break;

                    string piece = text.Substring(0, chars);
                    e.Graphics.DrawString(
                        piece, normal, Brushes.Black,
                        new RectangleF(e.MarginBounds.Left, y, area.Width, area.Height), format);
                    y += rows * lineHeight;

                    if (chars < text.Length)
                    {
                        remaining = text.Substring(chars);
                        break;
                    }

                    remaining = null;
                    index++;
                }

                e.HasMorePages = index < lines.Count;
            };

            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                try
                {
                    document.Print();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, ex.Message, "Printing failed");
                }
            }
        }
    }

    [STAThread]
    static void Main(string[] args)
    {
        System.Net.ServicePointManager.SecurityProtocol = System.Net.SecurityProtocolType.Tls12;
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        try
        {

            if (args.Contains("--self-test"))
            {
                SelfTest();
                return;
            }

            bool created;
            using (var mutex = new Mutex(true, "Local\\ArchipelagoSuiteTTYD", out created))
            {
                if (!created)
                    return;

                Application.Run(new CookingWindow());
            }
        }
        catch (Exception ex)
        {
            if (args.Contains("--self-test"))
            {
                File.WriteAllText(Path.Combine(AppPaths.UserFolder, "test-error.txt"),
                                  ex.ToString());
                Environment.ExitCode = 1;
            }
            else
            {
                MessageBox.Show(ex.Message, "TTYD Cooking", MessageBoxButtons.OK,
                                MessageBoxIcon.Error);
            }
        }
    }

    static void Assert(bool value, string message)
    {
        if (!value)
            throw new Exception(message);
    }

    static void SelfTest()
    {
        ConnectionSelfTest();
        KitchenSelfTest();

        string folder = AppPaths.Folder;
        string recipesFile = Path.Combine(folder, "recipes.json");
        var m = new CookingModel(recipesFile);

        Assert(m.Data.Length == 86, "catalog count");
        Assert(m.Base().Length == 57, "AP count");

        m.Scope = "journal";
        m.Version = "switch";
        Assert(m.Base().Length == 58, "Switch journal");

        m.Scope = "all";
        m.Version = "us";
        m.Cookbook = false;
        Assert(m.Visible().All(d => m.Alternatives(d).All(r => !r.cookbook)), "Cookbook filter");
        m.Cookbook = true;

        m.Query = "shroom";
        var first = m.Visible().Select(d => d.name).ToArray();
        m.Query = "mushroom";
        Assert(first.SequenceEqual(m.Visible().Select(d => d.name)), "name aliases");

        m.Checks["us:Choco Cake"] = true;
        string backup = m.Export();
        var n = new CookingModel(recipesFile);
        n.Import(backup);
        Assert(n.Checks["us:Choco Cake"], "backup roundtrip");

        bool rejected = false;
        try
        {
            n.Import("{\"format\":\"ttyd-cooking-checks-v1\",\"checks\":{\"us:Fake\":true}}");
        }
        catch
        {
            rejected = true;
        }
        Assert(rejected, "invalid backup rejected");

        m = new CookingModel(recipesFile);
        m.Stock = Wire.Json
                      .Deserialize<StockCatalog>(
                          File.ReadAllText(Path.Combine(folder, "cooking-stock.json")))
                      .recipes.ToDictionary(r => r.name);
        m.LiveMode = true;
        m.Availability = new KitchenAvailability { Known = true, Kitchen = true,
                                                   Owned = new HashSet<string> { "Mushroom" } };

        var fry = m.Data.First(d => d.apName == "Shroom Fry");
        Assert(m.Ready(fry), "single ingredient ready");
        m.Availability.Kitchen = false;
        Assert(!m.Ready(fry), "kitchen gate");
        m.Availability.Kitchen = true;

        var cake = m.Data.First(d => d.apName == "Choco Cake");
        m.Availability.Owned = new HashSet<string> { "Cake Mix", "Inky Sauce" };
        Assert(!m.Ready(cake), "Cookbook gate");
        m.Availability.Book = true;
        Assert(m.Ready(cake), "two ingredient ready");
        m.ServerChecks.Add("Choco Cake");
        Assert(!m.Ready(cake), "done not ready");

        m.LiveLocationsKnown = true;
        Assert(!m.Base().Any(), "disabled Cooksanity excluded");

        m.LiveLocationsKnown = false;
        m.ServerChecks.Clear();
        m.Availability.Owned = new HashSet<string> { "Mushroom" };

        var current = m.UpdateQueue();
        Assert(current != null, "queue starts with ready check");

        m.Availability.Owned.UnionWith(new[] { "Cake Mix", "Inky Sauce" });
        Assert(m.UpdateQueue() == current, "new items do not cycle queue");

        m.Query = "nothing matches";
        Assert(m.UpdateQueue() == current, "filters do not cycle queue");

        m.Availability.Kitchen = false;
        Assert(m.UpdateQueue() == current, "availability does not cycle queue");
        Assert(m.QueueSummary(current).Contains("Give the Contact Lens"),
               "blocked queue explains kitchen access");
        Assert(m.CardColor(current, true) == Color.FromArgb(102, 35, 40), "unavailable red");

        m.Availability.Kitchen = true;
        Assert(m.CardColor(current, true) == Color.FromArgb(35, 85, 49), "ready green");

        m.ServerChecks.Add(current.apName);
        var next = m.UpdateQueue();
        Assert(next != null && next != current, "completion advances queue");
        Assert(m.UpdateQueue() == next, "duplicate refresh does not advance");
        Assert(m.CardColor(current, true) == Color.Black &&
                   m.CardColor(current, false) == Color.Black,
               "completed black both themes");

        using (var window = new CookingWindow())
        {
            window.model.LiveMode = true;
            window.model.Availability =
                new KitchenAvailability { Known = true, Exact = true, Kitchen = true,
                                          Owned = new HashSet<string> { "Mushroom" },
                                          Source = "Dolphin live · test fixture" };
            window.RenderCards();
            window.Show();
            Application.DoEvents();

            using (var bitmap = new Bitmap(window.Width, window.Height))
            {
                window.DrawToBitmap(bitmap, new Rectangle(0, 0, window.Width, window.Height));
                bitmap.Save(Path.Combine(AppPaths.UserFolder, "native-preview.png"));
            }

            window.Close();
        }

        File.WriteAllText(Path.Combine(AppPaths.UserFolder, "test-result.txt"),
                          "PASS: ingredient streams, AP/Dolphin source selection, stale/mismatch " +
                          "protection, connection parsing, " +
                              "room isolation, server check updates, remembered settings, 86 " +
                              "outputs, 57 AP checks, " +
                              "58 Switch journal entries, Cookbook filter, search aliases, " +
                              "backup roundtrip, invalid import, " +
                              "native rendering.");
    }
}

#endregion
