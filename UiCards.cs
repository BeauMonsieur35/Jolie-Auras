using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace JolieAuras;

// Mise en page des réglages : cartes sur deux colonnes, une ligne par réglage (nom à gauche, réglage à droite).
internal static partial class Ui
{
    private static Vector4 CardBack => Night(0.105f);
    private static Vector4 Raised => Night(0.18f);

    // Bord droit de la zone en cours, en pixels d'écran.
    public static float Right { get; set; }

    private static float Em => ImGui.GetFontSize();
    private static float Pad => MathF.Round(Em * 0.8f);
    private static float RowHeight => ImGui.GetFrameHeight() + 2;
    private static float Between => MathF.Round(Em * 0.5f);

    // --- Recherche : chaque ligne dessinée dit où elle se trouve ; celle qu'on a choisie est surlignée.
    public sealed record Place(string Label, string Page, int Tab, string Fold);

    public static bool Collecting { get; set; }
    public static List<Place> Places { get; } = new();
    public static string Page { get; set; } = string.Empty;
    public static int PageTab { get; set; }
    private static string openFold = string.Empty;
    private static string found = string.Empty;
    private static double foundUntil;
    private static bool foundScroll;

    public static void ShowPlace(Place place)
    {
        found = place.Label;
        foundUntil = ImGui.GetTime() + 2.5;
        foundScroll = true;
        if (place.Fold.Length > 0) Opened.Add(place.Page + place.Fold);
    }

    // Champs et boutons plus clairs que les cartes, pour bien les voir.
    public static void PushFields()
    {
        Color(ImGuiCol.FrameBg, 0.155f, 0.155f, 0.155f);
        Color(ImGuiCol.FrameBgHovered, 0.20f, 0.20f, 0.20f);
        Color(ImGuiCol.Button, 0.18f, 0.18f, 0.18f);
        Color(ImGuiCol.ButtonHovered, 0.25f, 0.25f, 0.25f);
        Color(ImGuiCol.ButtonActive, 0.31f, 0.31f, 0.31f);
    }

    public static void PopFields() => ImGui.PopStyleColor(5);

    // --- Entre Split et Join, les lignes d'une partie se rangent deux par deux ; une seule colonne quand la fenêtre est étroite.
    private static bool paired;

    public static void Split() => paired = Right - ImGui.GetCursorScreenPos().X >= Em * 42;

    // L'ancienne seconde colonne : ses parties viennent maintenant à la suite, sur toute la largeur.
    public static void SecondColumn() { }

    public static void Join() => paired = false;

    // --- Parties d'une page : un titre, puis ses lignes sur un fond rayé. Le fond est peint avec la hauteur de l'image précédente.
    private static readonly Dictionary<string, float> Heights = new();
    private static readonly HashSet<string> Opened = new();
    private static (string Key, Vector2 At, float Right) card;

    // La partie en cours, et où en sont ses lignes. Une petite fenêtre ouverte par-dessus a la sienne (voir Keep).
    private struct Flow
    {
        public ulong Window; // liste de dessin de la partie ; 0 : aucune partie ouverte
        public bool Pairs, Waiting, Second, Placed;
        public Vector2 Next; // où ImGui se trouve après la ligne de gauche : si rien n'a été dessiné depuis, la suivante va à droite
        public float FreeY, Right;
        public int Line;
    }

    private static Flow flow;

    private static unsafe ulong WindowKey() => (ulong)ImGui.GetWindowDrawList().Handle;

    // Place une ligne : à gauche, à droite, ou sur toute la largeur. Peint sa bande.
    private static void PlaceRow(bool whole)
    {
        flow.Placed = false;
        if (titleRow || flow.Window == 0 || flow.Window != WindowKey()) return;
        flow.Placed = true;
        flow.Right = Right;
        flow.Second = false;
        var at = ImGui.GetCursorScreenPos();
        var middle = card.At.X + MathF.Round((card.Right - card.At.X) / 2);
        var gap = ImGui.GetStyle().ItemSpacing.Y;
        if (flow.Waiting && !whole && (at - flow.Next).LengthSquared() < 1)
        {
            flow.Waiting = false;
            flow.Second = true;
            ImGui.SetCursorScreenPos(new Vector2(at.X + middle + 1 - card.At.X, flow.FreeY));
            return;
        }

        flow.Waiting = false;
        var draw = ImGui.GetWindowDrawList();
        var ink = ImGui.GetColorU32(Night(flow.Line++ % 2 == 0 ? 0.105f : 0.082f));
        var (top, low) = (at.Y - gap / 2, at.Y + RowHeight + gap / 2);
        if (!flow.Pairs || whole) { draw.AddRectFilled(new Vector2(card.At.X, top), new Vector2(card.Right, low), ink); return; }
        draw.AddRectFilled(new Vector2(card.At.X, top), new Vector2(middle - 1, low), ink);
        draw.AddRectFilled(new Vector2(middle + 1, top), new Vector2(card.Right, low), ink);
        flow.Waiting = true;
        flow.FreeY = at.Y;
        Right = middle - 1 - Pad;
    }

    private static float TitleGap => MathF.Round(Between * 0.5f);

    private static void StartCard(string title, bool plain = false)
    {
        var at = ImGui.GetCursorScreenPos();
        card = ((Collecting ? "?" : string.Empty) + Page + title, at, Right);
        flow = new Flow { Window = WindowKey(), Pairs = paired && !plain && !Collecting };
        // Sous le titre seulement ; rien quand la partie n'a pas de lignes.
        var skip = plain ? 0 : TitleGap + RowHeight + ImGui.GetStyle().ItemSpacing.Y / 2;
        if (Heights.TryGetValue(card.Key, out var height) && height > skip + 4)
            ImGui.GetWindowDrawList().AddRectFilled(at + new Vector2(0, skip), new Vector2(Right, at.Y + height), ImGui.GetColorU32(Night(0.092f)), Round(3));
        ImGui.PushID(title);
        ImGui.Indent(Pad);
        ImGui.SetCursorScreenPos(new Vector2(at.X + Pad, at.Y + (plain ? Between * 0.7f : TitleGap)));
        Right -= Pad;
    }

    private static void CardTitle(string title, string help)
    {
        titleRow = true;
        Row(title, help);
        titleRow = false;
    }

    public static void Card(string title, string help = "")
    {
        StartCard(title);
        CardTitle(title, help);
        EndRow();
    }

    // Carte qui s'active.
    public static bool Card(string title, ref bool on, string help = "")
    {
        StartCard(title);
        CardTitle(title, help);
        // L'interrupteur suit le titre.
        (FromLeft, rowLeft) = (true, helpEnd + Em * 0.6f);
        var changed = Switch(ref on);
        FromLeft = false;
        EndRow();
        return changed;
    }

    // Carte avec un bouton à droite du titre.
    public static bool CardButton(string title, string button, string help = "")
    {
        StartCard(title);
        CardTitle(title, help);
        var pressed = PlaceButton(button);
        EndRow();
        return pressed;
    }

    // Carte repliée : une ligne avec le résumé du réglage. EndCard seulement quand elle est ouverte.
    public static bool Fold(string title, string summary, string help = "")
    {
        StartCard(title);
        CardTitle(title, help);
        var key = Page + title;
        var open = Collecting || Opened.Contains(key);
        ImGui.SetCursorScreenPos(new Vector2(helpEnd, rowAt.Y));
        if (ImGui.InvisibleButton("fold", new Vector2(MathF.Max(1, Right - helpEnd), RowHeight)) || TitleClicked())
        {
            if (!Opened.Remove(key)) Opened.Add(key);
        }

        if (ImGui.IsItemHovered()) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        var draw = ImGui.GetWindowDrawList();
        var middle = new Vector2(Right - Em * 0.25f, rowAt.Y + RowHeight / 2);
        var arm = Em * 0.22f;
        var ink = ImGui.GetColorU32(Muted);
        if (open)
        {
            draw.AddLine(middle + new Vector2(-arm * 1.6f, -arm * 0.8f), middle + new Vector2(-arm * 0.3f, arm * 0.6f), ink, 1.5f);
            draw.AddLine(middle + new Vector2(-arm * 0.3f, arm * 0.6f), middle + new Vector2(arm, -arm * 0.8f), ink, 1.5f);
        }
        else
        {
            draw.AddLine(middle + new Vector2(-arm, -arm * 1.3f), middle + new Vector2(arm * 0.3f, 0), ink, 1.5f);
            draw.AddLine(middle + new Vector2(arm * 0.3f, 0), middle + new Vector2(-arm, arm * 1.3f), ink, 1.5f);
            var size = ImGui.CalcTextSize(summary);
            var from = MathF.Max(helpEnd + Em * 0.6f, Right - Em - size.X);
            draw.PushClipRect(new Vector2(from, rowAt.Y), new Vector2(Right - Em * 0.8f, rowAt.Y + RowHeight), true);
            draw.AddText(new Vector2(from, rowAt.Y + (RowHeight - size.Y) / 2), ink, summary);
            draw.PopClipRect();
        }

        EndRow();
        if (open) { openFold = title; return true; }
        EndCard();
        return false;
    }

    private static bool TitleClicked() =>
        ImGui.IsWindowHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Left) && ImGui.IsMouseHoveringRect(rowAt, new Vector2(helpEnd, rowAt.Y + RowHeight));

    public static void EndCard()
    {
        var low = ImGui.GetCursorScreenPos().Y - ImGui.GetStyle().ItemSpacing.Y / 2 + (flow.Placed ? 0 : Between * 0.5f);
        flow = default;
        Heights[card.Key] = low - card.At.Y;
        ImGui.Unindent(Pad);
        ImGui.PopID();
        Right = card.Right;
        ImGui.SetCursorScreenPos(card.At);
        ImGui.Dummy(new Vector2(MathF.Max(1, Right - card.At.X), MathF.Max(1, low - card.At.Y)));
        ImGui.Dummy(new Vector2(1, Between * 0.3f));
        openFold = string.Empty;
    }

    // Carte sans titre.
    public static void Plain(string key) => StartCard(key, true);

    // --- Lignes. Les réglages se posent de droite à gauche ; celui qui remplit la place vient en dernier.
    private static Vector2 rowAt;
    private static float rowRight, rowLeft, helpEnd;

    // Les réglages suivants se posent à partir de la gauche (lignes de conditions).
    public static bool FromLeft { get; set; }

    // Une petite fenêtre ouverte depuis une ligne a ses propres lignes : on retrouve ensuite celle d'où on vient.
    public static object Keep()
    {
        var kept = (rowAt, rowRight, rowLeft, helpEnd, Right, FromLeft, flow);
        flow = default;
        return kept;
    }

    public static void Return(object kept) => (rowAt, rowRight, rowLeft, helpEnd, Right, FromLeft, flow) = ((Vector2, float, float, float, float, bool, Flow))kept;
    private static bool titleRow;

    public static void Row(string label, string help = "")
    {
        // Une ligne sans nom (condition, rangée de boutons) prend toute la largeur.
        PlaceRow(label.StartsWith("##", StringComparison.Ordinal));
        rowAt = ImGui.GetCursorScreenPos();
        rowRight = Right;
        rowLeft = rowAt.X;
        FromLeft = false;
        var cut = label.IndexOf("##", StringComparison.Ordinal);
        var shown = cut < 0 ? label : label[..cut];
        ImGui.PushID(label);
        if (Collecting && shown.Length > 0) Places.Add(new Place(shown, Page, PageTab, titleRow ? string.Empty : openFold));

        var draw = ImGui.GetWindowDrawList();
        if (!Collecting && shown.Length > 0 && shown == found && ImGui.GetTime() < foundUntil)
        {
            draw.AddRectFilled(rowAt - new Vector2(Em * 0.3f, 0), new Vector2(Right + Em * 0.3f, rowAt.Y + RowHeight), ImGui.GetColorU32(Gold with { W = 0.22f }));
            if (foundScroll) { ImGui.SetScrollHereY(0.4f); foundScroll = false; }
        }

        var high = RowHeight;
        Vector2 size;
        using (titleRow ? SectionHeading() : null)
        {
            var name = titleRow ? shown.ToUpperInvariant() : shown;
            size = ImGui.CalcTextSize(name);
            draw.AddText(new Vector2(rowAt.X, rowAt.Y + (high - size.Y) / 2), titleRow ? ImGui.GetColorU32(Gold) : ImGui.GetColorU32(ImGuiCol.Text), name);
        }

        helpEnd = rowAt.X + size.X;
        if (help.Length > 0) Help(help);
    }

    // Petit « ? » après le nom : l'explication n'apparaît qu'au survol.
    private static void Help(string help)
    {
        var radius = Em * 0.42f;
        var middle = new Vector2(helpEnd + Em * 0.45f + radius, rowAt.Y + RowHeight / 2);
        var over = ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(middle - new Vector2(radius * 1.3f), middle + new Vector2(radius * 1.3f));
        var ink = ImGui.GetColorU32(over ? Gold : Muted);
        var draw = ImGui.GetWindowDrawList();
        draw.AddCircle(middle, radius, ink, 20, 1f);
        var small = Em * 0.7f;
        var width = ImGui.CalcTextSize("?").X * 0.7f;
        draw.AddText(ImGui.GetFont(), small, middle - new Vector2(width / 2, small / 2), ink, "?");
        helpEnd = middle.X + radius;
        if (!over) return;
        ImGui.BeginTooltip();
        ImGui.PushTextWrapPos(Em * 24);
        ImGui.TextUnformatted(help);
        ImGui.PopTextWrapPos();
        ImGui.EndTooltip();
    }

    public static void EndRow()
    {
        ImGui.PopID();
        ImGui.SetCursorScreenPos(rowAt);
        ImGui.Dummy(new Vector2(MathF.Max(1, Right - rowAt.X), RowHeight));
        if (!flow.Placed || flow.Window != WindowKey()) return;
        Right = flow.Right;
        if (flow.Waiting) flow.Next = ImGui.GetCursorScreenPos();
    }

    // Réserve une place à droite et y met le curseur.
    private static void Take(float width, float height)
    {
        if (FromLeft)
        {
            ImGui.SetCursorScreenPos(new Vector2(MathF.Round(rowLeft), MathF.Round(rowAt.Y + (RowHeight - height) / 2)));
            rowLeft += width + Between;
            return;
        }

        rowRight -= width;
        ImGui.SetCursorScreenPos(new Vector2(MathF.Round(rowRight), MathF.Round(rowAt.Y + (RowHeight - height) / 2)));
        rowRight -= Between;
    }

    // Début de la place laissée au réglage qui remplit la ligne.
    private static float FillLeft => MathF.Max(rowAt.X + Em * 8.6f, helpEnd + Em * 0.7f);

    private static Vector2 SwitchSize => new(MathF.Round(Em * 1.9f), MathF.Round(Em * 1.05f));

    // Ligne sans interrupteur : sa place reste vide, pour que couleurs et styles soient toujours dans la même colonne.
    public static void NoSwitch() => Take(SwitchSize.X, SwitchSize.Y);

    public static bool Switch(ref bool on, string id = "on")
    {
        var size = SwitchSize;
        Take(size.X, size.Y);
        var at = ImGui.GetCursorScreenPos();
        var pressed = ImGui.InvisibleButton(id, size);
        if (ImGui.IsItemHovered()) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        if (pressed) on = !on;
        var draw = ImGui.GetWindowDrawList();
        var radius = size.Y / 2;
        draw.AddRectFilled(at, at + size, ImGui.GetColorU32(on ? Accent : Night(0.25f)), radius);
        draw.AddCircleFilled(new Vector2(on ? at.X + size.X - radius : at.X + radius, at.Y + radius), radius - 2, ImGui.GetColorU32(on && Bright(Accent) ? Night(0.065f) with { W = 1 } : Cream), 20);
        return pressed;
    }

    public static bool Swatch(ref Vector4 color, string id = "couleur", string name = "")
    {
        if (name.Length > 0)
        {
            var size = ImGui.CalcTextSize(name);
            rowRight -= size.X;
            ImGui.GetWindowDrawList().AddText(new Vector2(rowRight, rowAt.Y + (RowHeight - size.Y) / 2), ImGui.GetColorU32(Muted), name);
            rowRight -= Em * 0.35f;
        }

        var side = ImGui.GetFrameHeight();
        Take(side, side);
        var at = ImGui.GetCursorScreenPos();
        var changed = ImGui.ColorEdit4("##" + id, ref color, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.AlphaBar);
        // Contour discret : une couleur sombre reste visible sur la carte.
        ImGui.GetWindowDrawList().AddRect(at, at + new Vector2(side), ImGui.GetColorU32(Night(0.33f)), Round(6));
        return changed;
    }

    // Texte court dans la ligne.
    public static void Word(string text, Vector4? color = null)
    {
        var size = ImGui.CalcTextSize(text);
        Take(size.X, size.Y);
        ImGui.GetWindowDrawList().AddText(ImGui.GetCursorScreenPos(), ImGui.GetColorU32(color ?? Muted), text);
    }

    public static void Picture(ImTextureID texture)
    {
        var side = ImGui.GetFrameHeight();
        Take(side, side);
        ImGui.Image(texture, new Vector2(side));
    }

    // Pastille d'une couleur toute prête, cerclée quand c'est celle en cours.
    public static bool Dot(Vector4 color, string name, bool on)
    {
        var side = ImGui.GetFrameHeight();
        rowRight += Between * 0.4f;
        Take(side, side);
        var at = ImGui.GetCursorScreenPos();
        var pressed = ImGui.InvisibleButton("##" + name, new Vector2(side));
        var over = ImGui.IsItemHovered();
        var draw = ImGui.GetWindowDrawList();
        draw.AddCircleFilled(at + new Vector2(side / 2), side * 0.34f, ImGui.GetColorU32(color));
        if (on || over) draw.AddCircle(at + new Vector2(side / 2), side * 0.46f, ImGui.GetColorU32(on ? Cream : Muted), 0, Round(2));
        if (over) ImGui.SetTooltip(name);
        return pressed;
    }

    // Image à cliquer, pâle quand elle est éteinte.
    public static bool PictureToggle(ImTextureID texture, string id, string tip, bool on)
    {
        var side = ImGui.GetFrameHeight();
        Take(side, side);
        var at = ImGui.GetCursorScreenPos();
        var pressed = ImGui.InvisibleButton("##" + id, new Vector2(side));
        var over = ImGui.IsItemHovered();
        ImGui.GetWindowDrawList().AddImage(texture, at, at + new Vector2(side), Vector2.Zero, Vector2.One, ImGui.GetColorU32(new Vector4(1, 1, 1, on ? 1f : over ? 0.45f : 0.2f)));
        if (over) ImGui.SetTooltip(tip);
        return pressed;
    }

    // Monter, descendre, retirer : même trio au bout de chaque ligne d'une liste. -1, 1, 0, ou rien.
    public static int? Order(bool remove = true)
    {
        int? move = null;
        var side = ImGui.GetFrameHeight();
        if (remove)
        {
            Take(side, side);
            ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, Vector2.Zero);
            if (ImGui.Button("x##retirer", new Vector2(side))) move = 0;
            ImGui.PopStyleVar();
        }

        Take(side, side);
        if (ImGui.ArrowButton("##bas", ImGuiDir.Down)) move = 1;
        rowRight += Between - 2;
        Take(side, side);
        if (ImGui.ArrowButton("##haut", ImGuiDir.Up)) move = -1;
        return move;
    }

    // Bouton « police et taille » avec un petit crayon : ouvre le style du texte.
    // PillWidth : plus étroit quand la ligne porte aussi l'alignement du texte.
    public static float PillWidth { get; set; } = 9;

    public static bool Pill(string text)
    {
        var width = FromLeft ? Em * 9 : MathF.Max(Em * 5, MathF.Min(Em * PillWidth, rowRight - FillLeft));
        Take(width, ImGui.GetFrameHeight());
        var at = ImGui.GetCursorScreenPos();
        ImGui.PushStyleColor(ImGuiCol.Button, Night(0.155f));
        var pressed = ImGui.Button("##style", new Vector2(width, 0));
        ImGui.PopStyleColor();
        var high = ImGui.GetFrameHeight();
        var draw = ImGui.GetWindowDrawList();
        draw.PushClipRect(at, at + new Vector2(width - Em * 1.2f, high), true);
        draw.AddText(at + ImGui.GetStyle().FramePadding, ImGui.GetColorU32(ImGuiCol.Text), text);
        draw.PopClipRect();
        var tip = at + new Vector2(width - Em * 1.05f, high / 2 + Em * 0.28f);
        var end = tip + new Vector2(Em * 0.55f, -Em * 0.55f);
        var ink = ImGui.GetColorU32(Gold);
        draw.AddLine(tip + new Vector2(Em * 0.1f, -Em * 0.1f), end, ink, MathF.Max(2, Em * 0.14f));
        draw.AddLine(tip, tip + new Vector2(Em * 0.15f, -Em * 0.15f), ink, 1f);
        return pressed;
    }

    public static bool PlaceButton(string label, bool danger = false)
    {
        var cut = label.IndexOf("##", StringComparison.Ordinal);
        var width = ImGui.CalcTextSize(cut < 0 ? label : label[..cut]).X + ImGui.GetStyle().FramePadding.X * 2;
        Take(width, ImGui.GetFrameHeight());
        ImGui.PushStyleColor(ImGuiCol.Button, danger ? new Vector4(0.45f, 0.13f, 0.13f, 1f) : Raised);
        if (danger)
        {
            // Reste rouge au survol et au clic.
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.62f, 0.18f, 0.18f, 1f));
            ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(0.72f, 0.22f, 0.22f, 1f));
        }

        var pressed = ImGui.Button(label);
        ImGui.PopStyleColor(danger ? 3 : 1);
        return pressed;
    }

    // Valeur (à saisir ou à glisser) avec « - » et « + ».
    public static bool Box(ref int value, int min, int max, string format = "%d", string id = "valeur")
    {
        ImGui.PushID(id);
        var step = BoxSteps();
        Take(Em * 3.4f, ImGui.GetFrameHeight());
        ImGui.SetNextItemWidth(Em * 3.4f);
        var changed = ImGui.DragInt("##v", ref value, MathF.Max(0.05f, (max - min) / 300f), min, max, format, ImGuiSliderFlags.AlwaysClamp);
        if (step != 0 && Math.Clamp(value + step, min, max) is var next && next != value) { value = next; changed = true; }
        ImGui.PopID();
        return changed;
    }

    public static bool Box(ref float value, float min, float max, string format, float by, string id = "valeur")
    {
        ImGui.PushID(id);
        var step = BoxSteps();
        Take(Em * 3.4f, ImGui.GetFrameHeight());
        ImGui.SetNextItemWidth(Em * 3.4f);
        var changed = ImGui.DragFloat("##v", ref value, (max - min) / 300f, min, max, format, ImGuiSliderFlags.AlwaysClamp);
        if (step != 0 && Math.Clamp(MathF.Round((value + step * by) / by) * by, min, max) is var next && next != value) { value = next; changed = true; }
        ImGui.PopID();
        return changed;
    }

    // Bouton lecture : un triangle doré.
    public static bool PlayButton(string id = "lecture")
    {
        var side = ImGui.GetFontSize() + 10;
        Take(side, side);
        var pressed = ImGui.Button("##" + id, new Vector2(side));
        var middle = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) / 2;
        var half = side * 0.22f;
        ImGui.GetWindowDrawList().AddTriangleFilled(middle + new Vector2(-half * 0.8f, -half), middle + new Vector2(half, 0), middle + new Vector2(-half * 0.8f, half), ImGui.GetColorU32(Gold));
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Écouter");
        return pressed;
    }

    private static int BoxSteps()
    {
        var side = ImGui.GetFontSize() + 10;
        Take(side, side);
        var step = StepButton("+") ? 1 : 0;
        rowRight += Between - 2;
        Take(side, side);
        if (StepButton("-")) step = -1;
        rowRight += Between - 4;
        return step;
    }

    // Trait à glisser, sur la place qui reste.
    private static bool Track(ref float part)
    {
        var left = FillLeft;
        var width = rowRight - left;
        if (width < Em * 1.5f) return false;
        Take(width, RowHeight);
        var at = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton("trait", new Vector2(width, RowHeight));
        var active = ImGui.IsItemActive();
        var hot = active || ImGui.IsItemHovered();
        var changed = false;
        if (active && Math.Clamp((ImGui.GetMousePos().X - at.X) / width, 0, 1) is var next && next != part) { part = next; changed = true; }
        var draw = ImGui.GetWindowDrawList();
        var y = at.Y + RowHeight / 2;
        var x = at.X + width * Math.Clamp(part, 0, 1);
        draw.AddRectFilled(new Vector2(at.X, y - 2), new Vector2(at.X + width, y + 2), ImGui.GetColorU32(Night(0.21f)), 2);
        draw.AddRectFilled(new Vector2(at.X, y - 2), new Vector2(x, y + 2), ImGui.GetColorU32(Gold), 2);
        draw.AddCircleFilled(new Vector2(x, y), Em * (hot ? 0.36f : 0.31f), ImGui.GetColorU32(Cream), 20);
        return changed;
    }

    public static void List(string preview, Action list, float width = 0, string id = "liste")
    {
        var left = FillLeft;
        if (width <= 0) width = MathF.Max(Em * 5, rowRight - left);
        Take(width, ImGui.GetFrameHeight());
        ImGui.SetNextItemWidth(width);
        if (!ImGui.BeginCombo("##" + id, preview, ImGuiComboFlags.HeightLarge)) return;
        list();
        ImGui.EndCombo();
    }

    public static bool Segments(ref int index, string[] names, float width = 0, string id = "choix")
    {
        if (width <= 0) width = MathF.Max(Em * 5, rowRight - FillLeft);
        var each = MathF.Floor((width - 2 * (names.Length - 1)) / names.Length);
        Take(width, ImGui.GetFrameHeight());
        var at = ImGui.GetCursorScreenPos();
        var changed = false;
        ImGui.PushID(id);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(2, ImGui.GetStyle().FramePadding.Y));
        for (var i = 0; i < names.Length; i++)
        {
            ImGui.SetCursorScreenPos(at + new Vector2(i * (each + 2), 0));
            var on = i == index;
            ImGui.PushStyleColor(ImGuiCol.Button, on ? Night(0.29f) : Night(0.155f));
            ImGui.PushStyleColor(ImGuiCol.Text, on ? Gold : Muted);
            if (ImGui.Button($"{names[i]}##{i}", new Vector2(each, 0)) && !on) { index = i; changed = true; }
            ImGui.PopStyleColor(2);
        }

        ImGui.PopStyleVar();
        ImGui.PopID();
        return changed;
    }

    // Choix d'une forme de jauge : un bouton dessiné par forme, son nom au survol.
    public static bool ShapeChoice(ref int index, IReadOnlyList<(int Figure, string Name)> choices)
    {
        var width = MathF.Max(Em * 5, rowRight - FillLeft);
        var count = choices.Count;
        var each = MathF.Floor((width - 2 * (count - 1)) / count);
        var high = ImGui.GetFrameHeight();
        Take(width, high);
        var at = ImGui.GetCursorScreenPos();
        var changed = false;
        ImGui.PushID("forme");
        for (var i = 0; i < count; i++)
        {
            var corner = at + new Vector2(i * (each + 2), 0);
            ImGui.SetCursorScreenPos(corner);
            var on = i == index;
            ImGui.PushStyleColor(ImGuiCol.Button, on ? Night(0.29f) : Night(0.155f));
            if (ImGui.Button("##" + i, new Vector2(each, high)) && !on) { index = i; changed = true; }
            ImGui.PopStyleColor();
            if (ImGui.IsItemHovered()) ImGui.SetTooltip(choices[i].Name);
            var side = MathF.Round(MathF.Min(each, high) * 0.72f);
            var tint = on ? Gold : Muted;
            Shapes.Fill(ImGui.GetWindowDrawList(), choices[i].Figure, corner + new Vector2(MathF.Round((each - side) / 2), MathF.Round((high - side) / 2)), side, _ => tint);
        }

        ImGui.PopID();
        return changed;
    }

    // --- Lignes toutes faites.
    public static bool Toggle(string label, ref bool on, string help = "")
    {
        Row(label, help);
        var changed = Switch(ref on);
        EndRow();
        return changed;
    }

    public static bool Number(string label, ref int value, int min, int max, string help = "", string format = "%d")
    {
        Row(label, help);
        var changed = Box(ref value, min, max, format);
        var part = (value - min) / (float)Math.Max(1, max - min);
        if (Track(ref part) && min + (int)MathF.Round(part * (max - min)) is var next && next != value) { value = next; changed = true; }
        EndRow();
        return changed;
    }

    public static bool Number(string label, ref float value, float min, float max, string help = "", string format = "%.1f", float by = 0.1f)
    {
        Row(label, help);
        var changed = Box(ref value, min, max, format, by);
        var part = (value - min) / (max - min);
        if (Track(ref part) && MathF.Round((min + part * (max - min)) / by) * by is var next && next != value) { value = next; changed = true; }
        EndRow();
        return changed;
    }

    public static bool Input(string label, ref string text, string hint, int length, string help = "")
    {
        Row(label, help);
        var width = MathF.Max(Em * 5, rowRight - FillLeft);
        Take(width, ImGui.GetFrameHeight());
        ImGui.SetNextItemWidth(width);
        var changed = ImGui.InputTextWithHint("##texte", hint, ref text, length);
        EndRow();
        return changed;
    }

    public static void Search(ref string text, string hint, float width)
    {
        Take(width, ImGui.GetFrameHeight());
        ImGui.SetNextItemWidth(width);
        ImGui.InputTextWithHint("##recherche", hint, ref text, 40);
    }

    // Champ de texte à poser dans une ligne de condition.
    public static bool Field(ref string text, string hint, int length, float width)
    {
        Take(width, ImGui.GetFrameHeight());
        ImGui.SetNextItemWidth(width);
        return ImGui.InputTextWithHint("##champ", hint, ref text, length);
    }

    public static bool Typed(ref float value, float width, string format = "%.1f")
    {
        Take(width, ImGui.GetFrameHeight());
        ImGui.SetNextItemWidth(width);
        return ImGui.InputFloat("##saisie", ref value, 0, 0, format);
    }

    // Nombre à saisir, sans curseur (grandes valeurs).
    public static bool Amount(string label, ref int value, int step, string help = "")
    {
        Row(label, help);
        var width = MathF.Max(Em * 5, MathF.Min(Em * 10, rowRight - FillLeft));
        Take(width, ImGui.GetFrameHeight());
        ImGui.SetNextItemWidth(width);
        var changed = ImGui.InputInt("##nombre", ref value, step, step * 10);
        EndRow();
        return changed;
    }

    // Phrase grise sur toute la largeur : seulement pour un état utile (connexion, rien de choisi).
    public static void Note(string text, Vector4? color = null)
    {
        ImGui.PushTextWrapPos(Right - ImGui.GetWindowPos().X + ImGui.GetScrollX());
        ImGui.PushStyleColor(ImGuiCol.Text, color ?? Muted);
        ImGui.TextWrapped(text);
        ImGui.PopStyleColor();
        ImGui.PopTextWrapPos();
    }

    // Haut d'une page : titre, interrupteur du module et onglets.
    public static bool Head(string title, IDisposable? font, ref bool on, bool module, string[] tabs, ref int tab, Action? more = null)
    {
        rowAt = ImGui.GetCursorScreenPos();
        Vector2 size;
        using (font)
        {
            size = ImGui.CalcTextSize(title);
            ImGui.GetWindowDrawList().AddText(rowAt with { Y = rowAt.Y + (MathF.Max(RowHeight, size.Y) - size.Y) / 2 }, ImGui.GetColorU32(Cream), title);
        }

        var high = MathF.Max(RowHeight, size.Y);
        rowAt.Y += (high - RowHeight) / 2;
        rowLeft = rowAt.X + size.X + Em * 0.7f;
        FromLeft = true;
        var changed = module && Switch(ref on, "module");
        FromLeft = false;
        // Boutons de droite, sur la ligne du titre.
        rowRight = Right;
        more?.Invoke();
        if (tabs.Length > 1) PageTabs(tabs, ref tab);
        ImGui.SetCursorScreenPos(rowAt);
        ImGui.Dummy(new Vector2(1, high + Between * 0.8f));
        return changed;
    }

    public static void Gap() => ImGui.Dummy(new Vector2(1, Em * 0.3f));

    // Onglets du haut d'une page : texte doré et filet sous celui qui est ouvert.
    public static bool PageTabs(string[] names, ref int index)
    {
        var gap = Em * 1.1f;
        var width = names.Sum(n => ImGui.CalcTextSize(n).X) + gap * (names.Length - 1);
        if (!FromLeft) rowRight = Right;
        Take(width, RowHeight);
        var at = ImGui.GetCursorScreenPos();
        var changed = false;
        for (var i = 0; i < names.Length; i++)
        {
            var size = ImGui.CalcTextSize(names[i]);
            ImGui.SetCursorScreenPos(at);
            if (ImGui.InvisibleButton("onglet" + i, new Vector2(size.X, RowHeight)) && i != index) { index = i; changed = true; }
            var hot = ImGui.IsItemHovered();
            var draw = ImGui.GetWindowDrawList();
            draw.AddText(new Vector2(at.X, at.Y + (RowHeight - size.Y) / 2), ImGui.GetColorU32(i == index || hot ? Cream : Muted), names[i]);
            if (i == index) draw.AddRectFilled(new Vector2(at.X, at.Y + RowHeight), new Vector2(at.X + size.X, at.Y + RowHeight + 2), ImGui.GetColorU32(Gold));
            at.X += size.X + gap;
        }

        return changed;
    }
}
