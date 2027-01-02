using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;

namespace JolieAuras;

// Pages des modules : cooldown tracker, incantation, GCD, nameplates, journal, textes flottants.
public sealed partial class SettingsWindow
{
    private static readonly string[] LeftRight = { "Gauche", "Droite" };
    private static readonly string[] CrystalTints = { "Bleu et or", "Thème" };

    // --- Incantation et GCD : mêmes cartes, plus celles propres à chaque barre.
    private void DrawTimerPage(TimerBarConfig c)
    {
        var cast = c as CastBarConfig;
        var gcd = c as GcdBarConfig;
        var foe = c as TargetCastConfig;
        Ui.Columns();

        if (foe != null)
        {
            if (Ui.CardButton("Apparence", "Copier le joueur", "Détachée du cadre Cible, qui n'affiche plus la sienne.\nCopier le joueur : reprend tous les réglages de ta barre d'incantation, sauf sa place.")) { foe.CopyFrom(Config.CastBar); foe.Styled = true; touched = true; }
        }
        else if (gcd == null) Ui.Card("Apparence");
        else if (Ui.CardButton("Apparence", "Copier l'incantation", "Copier l'incantation : reprend tous les réglages de la barre d'incantation, sauf sa place.")) { gcd.CopyFrom(Config.CastBar); touched = true; }
        Num("Largeur", c.Width, 50, 1000, v => c.Width = v);
        Num("Hauteur", c.Height, 2, 100, v => c.Height = v);
        Num("Opacité", c.Alpha, 10, 100, v => c.Alpha = v, format: "%d %%");
        One("Couleur", c.Color, v => c.Color = v);
        One("Fond", c.BackColor, v => c.BackColor = v);
        Texture(c.Texture, v => c.Texture = v);
        Edge("Bordure", c.Border, v => c.Border = v, c.BorderWidth, 6, v => c.BorderWidth = v, c.BorderColor, v => c.BorderColor = v);
        Edge("Trait au bout", c.Spark, v => c.Spark = v, c.SparkWidth, 10, v => c.SparkWidth = v, c.SparkColor, v => c.SparkColor = v);
        Seg("Remplissage", new[] { "Se remplit", "Se vide" }, c.Drain ? 1 : 0, v => c.Drain = v == 1);
        Seg("Départ", LongAligns, c.Origin switch { Align.Start => 0, Align.Center => 1, _ => 2 }, v => c.Origin = v switch { 0 => Align.Start, 1 => Align.Center, _ => Align.End }, "Le côté d'où la barre se remplit, ou vers lequel elle se vide.\nCentre : des deux côtés à la fois.");
        Ui.EndCard();
        PositionCard(gcd != null ? "gcdbar" : foe != null ? "castcible" : "castbar");

        Ui.SecondColumn();
        Ui.Card("Quand l'afficher");
        VisibleRow(c.CombatOnly, c.CalmOnly, (a, b) => (c.CombatOnly, c.CalmOnly) = (a, b));
        if (gcd == null) Tog("Cacher celle du jeu", c.HideGame, v => c.HideGame = v);
        else
        {
            Tog("Masquer en incantant", gcd.HideCasting, v => gcd.HideCasting = v, "La barre ne s'affiche pas pour les sorts à incantation.");
            TogTint("Visible quand prêt", gcd.ShowReady, v => gcd.ShowReady = v, gcd.ReadyColor, v => gcd.ReadyColor = v, "Reste affichée, pleine et dans cette couleur, quand le GCD est disponible.");
        }

        Ui.EndCard();

        Ui.Card("Textes");
        TextRow(gcd != null ? "Texte" : "Nom du sort", c.ShowName, v => c.ShowName = v, c.Name, c.NameAlign, v => c.NameAlign = v);
        if (gcd != null)
        {
            var text = gcd.Text;
            if (Ui.Input("Texte affiché", ref text, "Recharge", 60)) { gcd.Text = text; touched = true; }
        }

        TextRow("Temps", c.ShowTime, v => c.ShowTime = v, c.Time, c.TimeAlign, v => c.TimeAlign = v);
        Pick("Format du temps", CastTimes, c.TimeFormat, v => c.TimeFormat = v);
        Num("Après la virgule", c.Decimals, 0, 2, v => c.Decimals = v, "Nombre de chiffres après la virgule.");
        Ui.EndCard();

        if (cast != null)
        {
            Ui.Card("Slidecast");
            TogTint("Zone sur la barre", cast.Slide, v => cast.Slide = v, cast.SlideColor, v => cast.SlideColor = v);
            Num("Durée", cast.SlideMs, 100, 1500, v => cast.SlideMs = v, "Fin de l'incantation où tu peux déjà bouger sans la perdre.", "%d ms");
            Ui.EndCard();
        }

        if (gcd != null)
        {
            Ui.Card("Mise en mémoire", "Fin du GCD où le jeu garde déjà ta prochaine action.");
            TogTint("Zone sur la barre", gcd.Queue, v => gcd.Queue = v, gcd.QueueColor, v => gcd.QueueColor = v);
            Num("Durée", gcd.QueueMs, 100, 1500, v => gcd.QueueMs = v, format: "%d ms");
            Ui.EndCard();
        }

        if (foe != null)
        {
            Ui.Card("Changement de couleur");
            One("Interruptible", foe.InterruptColor, v => foe.InterruptColor = v);
            TogTint("Incantation interrompue", foe.ShowStopped, v => foe.ShowStopped = v, foe.StoppedColor, v => foe.StoppedColor = v);
            Ui.EndCard();
        }

        if (TogCard("Icône du sort", c.ShowIcon, v => c.ShowIcon = v))
        {
            Num("Taille", c.IconSize, 10, 300, v => c.IconSize = v);
            Num("Écart", c.IconGap, 0, 100, v => c.IconGap = v);
            Num("Décalage X", c.IconX, -500, 500, v => c.IconX = v);
            Num("Décalage Y", -c.IconY, -500, 500, v => c.IconY = -v);
            Seg("Côté", LeftRight, c.IconRight ? 1 : 0, v => c.IconRight = v == 1);
            Num("Opacité", c.IconAlpha, 10, 100, v => c.IconAlpha = v, format: "%d %%");
            Edge("Bordure", c.IconBorder, v => c.IconBorder = v, c.IconBorderWidth, 6, v => c.IconBorderWidth = v, c.IconBorderColor, v => c.IconBorderColor = v, "Bordure unie, à la place du cadre du jeu.");
        }

        Ui.EndCard();

        Ui.Join();
        if (cast == null) return;

        if (Ui.CardButton("Conditions", "+ Condition", "La première condition vraie donne sa couleur à la barre.")) { cast.Rules.Add(new CastRule()); touched = true; }
        TogTint("Slidecast atteint", cast.SlideTint, v => cast.SlideTint = v, cast.SlideReached, v => cast.SlideReached = v);
        TogTint("Cible hors de portée", cast.RangeTint, v => cast.RangeTint = v, cast.RangeColor, v => cast.RangeColor = v);
        TogTint("Incantation interrompue", cast.ShowStopped, v => cast.ShowStopped = v, cast.StoppedColor, v => cast.StoppedColor = v);
        (int, int)? edit = null;
        for (var i = 0; i < cast.Rules.Count; i++)
        {
            var rule = cast.Rules[i];
            Ui.Row("##regle" + i);
            if (Ui.Order() is { } move) edit = (i, move);
            if (rule.Type == CastRuleType.TimeLeft)
            {
                var seconds = rule.Seconds;
                if (Ui.Box(ref seconds, 0, 30, "%.1f s", 0.1f)) { rule.Seconds = seconds; touched = true; }
            }

            Ui.FromLeft = true;
            Tint(rule.Color, v => rule.Color = v);
            Choice(CastRuleNames, (int)rule.Type, v => { rule.Type = (CastRuleType)v; rule.Id = 0; }, ImGui.GetFontSize() * 13, "type");
            if (rule.Type != CastRuleType.TimeLeft) Ui.List(rule.Id == 0 ? "Choisir" : rule.Type == CastRuleType.Spell ? Overlay.ActionName(rule.Id) : Overlay.StatusName(rule.Id), () => { if (CastRuleList(rule)) touched = true; }, ImGui.GetFontSize() * 13, "quoi");
            Ui.EndRow();
        }

        Reorder(cast.Rules, edit);
        Ui.EndCard();
    }

    private void DrawLastCastPage()
    {
        var c = Config.LastCast;
        Ui.Columns();
        Ui.Card("Apparence");
        Num("Taille", c.IconSize, 16, 200, v => c.IconSize = v);
        AlphaRow(c.Alpha, v => c.Alpha = v);
        Ui.EndCard();
        PositionCard("lastcast");
        Ui.SecondColumn();
        Ui.Card("Quand l'afficher");
        VisibleRow(c.CombatOnly, c.CalmOnly, (a, b) => (c.CombatOnly, c.CalmOnly) = (a, b));
        Num("Disparaît après", c.HideAfter, 0, 30, v => c.HideAfter = v, "0 : ne disparaît jamais.", "%d s");
        Ui.EndCard();
        if (Ui.CardButton("Selon le job", "Tous", "Clique sur un job pour masquer l'icône quand tu le joues, reclique pour l'afficher. Pâle : masquée.")) { c.HiddenJobs.Clear(); touched = true; }
        foreach (var (role, jobs) in JobTints.Rows)
        {
            Ui.Row(role);
            foreach (var (job, id) in jobs.Reverse())
            {
                var on = !c.HiddenJobs.Contains(id);
                if (!Ui.PictureToggle(Jobs.Picture(id), job, $"{plugin.Data.JobName(id)} : {(on ? "affiché" : "masqué")}", on)) continue;
                if (on) c.HiddenJobs.Add(id);
                else c.HiddenJobs.Remove(id);
                touched = true;
            }

            Ui.EndRow();
        }

        Ui.EndCard();
        Ui.Card("Textes");
        TextRow("Nom du sort", c.ShowName, v => c.ShowName = v, c.Name);
        Pick("Côté du nom", CdSides, Math.Max(0, Array.IndexOf(CdSideValues, c.NameSide)), v => c.NameSide = CdSideValues[v]);
        Ui.EndCard();
        Ui.Join();
    }

    // --- Cooldown tracker.
    private void DrawTrackerPage()
    {
        var c = Config.Cooldowns;
        Ui.Columns();
        var free = !c.Anchored;
        var found = !free && (Config.PartyFrames.Enabled || DelvAnchors.PartyFrames(4, ImGui.GetMainViewport().Size) != null);
        Ui.Card("Apparence");
        Num("Taille", c.IconSize, 14, 80, v => c.IconSize = v);
        AlphaRow(c.Alpha, v => c.Alpha = v);
        Num("Écart", c.Spacing, 0, 20, v => c.Spacing = v);
        Num("Par ligne", c.PerLine, 1, 20, v => c.PerLine = v);
        // Sur les côtés d'un cadre, les icônes se rangent toujours contre lui.
        if (Ui.Collecting || (found && c.Side is Side.Below or Side.Above)) Seg("Alignement", LongAligns, Math.Max(0, Array.IndexOf(CdAlignValues, c.Align)), v => c.Align = CdAlignValues[v]);
        Tog("Resserrer", c.Collapse, v => c.Collapse = v, "Les icônes restantes prennent la place de celles qui disparaissent.");
        if (!found)
        {
            Tog("Icône du job", c.ShowJob, v => c.ShowJob = v);
            Num("Écart des joueurs", c.RowGap, 0, 60, v => c.RowGap = v);
        }

        Seg("Aperçu", new[] { "Non", "Groupe", "8 joueurs" }, !c.Preview ? 0 : c.PreviewFull ? 2 : 1, v => { c.Preview = v > 0; if (v > 0) c.PreviewFull = v == 2; }, "Faux groupe, tant que les réglages sont ouverts.");
        Ui.EndCard();

        Ui.Card("Position", "Tracker libre : déverrouille pour le déplacer à la souris.\nX et Y : distance entre le point de fixation et le milieu de la liste.");
        Tog("Tracker libre", free, v => c.Anchored = !v, "Une petite liste à part : icône du job, nom du joueur et ses sorts.\nSinon, les icônes sont sur le cadre de chaque joueur du groupe.");
        if (!free && !found) Ui.Note("Cadres du groupe introuvables : la liste libre est utilisée.", new Vector4(1f, 0.6f, 0.3f, 1));
        if (found || Ui.Collecting)
        {
            Pick("Côté", CdSides, Math.Max(0, Array.IndexOf(CdSideValues, c.Side)), v => c.Side = CdSideValues[v]);
            Num("Décalage X", c.OffsetX, -300, 300, v => c.OffsetX = v);
            Num("Décalage Y", -c.OffsetY, -300, 300, v => c.OffsetY = -v);
        }

        if (!found || Ui.Collecting)
        {
            PlaceRows("cooldowns");
            AttachRows("cooldowns");
        }

        Ui.EndCard();
        DrawTrackerJob(c);

        Ui.SecondColumn();
        Ui.Card("Quand l'afficher");
        VisibleRow(c.CombatOnly, c.CalmOnly, (a, b) => (c.CombatOnly, c.CalmOnly) = (a, b));
        Pick("Icônes", CdVisibility, c.Visibility, v => c.Visibility = v);
        Tog("Sorts offensifs", c.Offense, v => c.Offense = v);
        Tog("Défensifs et soins", c.Defense, v => c.Defense = v);
        Tog("Mes propres sorts", c.ShowSelf, v => c.ShowSelf = v);
        Tog("Hors groupe", c.ShowSolo, v => c.ShowSolo = v, "S'affiche aussi quand je suis seul.");
        Tog("En instance seulement", c.DutyOnly, v => c.DutyOnly = v);
        Ui.EndCard();

        Ui.Card("Textes");
        if (!found) TextRow("Nom des joueurs", c.ShowNames, v => c.ShowNames = v, c.Names());
        TextRow("Temps de l'effet", c.ShowDuration, v => c.ShowDuration = v, c.Effect(Config));
        // Sans recharges affichées, leurs réglages ne servent à rien.
        if (c.Visibility != 3 || Ui.Collecting)
        {
            var time = c.Time(Config);
            var look = new TextLook { Font = c.TimeFont ?? Config.CooldownFont, Color = c.TimeColor ?? Config.CooldownColor, Outline = c.TimeOutline ?? Config.CooldownOutline, OutlineColor = c.TimeOutlineColor ?? Config.CooldownOutlineColor, OutlineWidth = c.TimeOutlineWidth ?? Config.CooldownOutlineWidth, Size = time.Size, X = time.X, Y = time.Y, ReachX = 300, ReachY = 300 };
            // Par défaut : suit de nouveau « Toutes les icônes ».
            look.Normal = () => new TextLook { Font = Config.CooldownFont, Color = Config.CooldownColor, Outline = Config.CooldownOutline, OutlineColor = Config.CooldownOutlineColor, OutlineWidth = Config.CooldownOutlineWidth, Size = Math.Clamp((int)MathF.Round(c.IconSize * 0.68f * Config.CooldownTextSize / 100f), 8, 80), X = Config.CooldownX, Y = Config.CooldownY };
            if (TextRow("Temps de recharge", c.ShowTime, v => c.ShowTime = v, look, "Tant que tu n'y touches pas : police et couleurs de « Toutes les icônes »."))
            {
                (c.TimeSize, c.TimeX, c.TimeY) = (look.Size, look.X, look.Y);
                if (look.Reset) (c.TimeFont, c.TimeColor, c.TimeOutline, c.TimeOutlineWidth, c.TimeOutlineColor) = (null, null, null, null, null);
                // Seulement ce qui a changé : le reste continue de suivre « Toutes les icônes ».
                if (look.Font != (c.TimeFont ?? Config.CooldownFont)) c.TimeFont = look.Font;
                if (look.Color != (c.TimeColor ?? Config.CooldownColor)) c.TimeColor = look.Color;
                if (look.Outline != (c.TimeOutline ?? Config.CooldownOutline)) c.TimeOutline = look.Outline;
                if (look.OutlineWidth != (c.TimeOutlineWidth ?? Config.CooldownOutlineWidth)) c.TimeOutlineWidth = look.OutlineWidth;
                if (look.OutlineColor != (c.TimeOutlineColor ?? Config.CooldownOutlineColor)) c.TimeOutlineColor = look.OutlineColor;
            }

            TextRow("Charges", null, null, c.ChargeText());
        }

        Ui.EndCard();
        Ui.Card("Pendant l'effet");
        Tog("Surbrillance", c.Glow, v => c.Glow = v);
        if (c.Glow || Ui.Collecting)
        {
            One("Défensifs", c.GlowDefense, v => c.GlowDefense = v);
            One("Offensifs", c.GlowOffense, v => c.GlowOffense = v);
            One("Autres", c.GlowColor, v => c.GlowColor = v);
        }

        if (found || Ui.Collecting)
        {
            Tog("Sur la barre de vie", c.ActiveOnBar, v => c.ActiveOnBar = v, "L'icône monte au milieu de la barre de vie tant que l'effet dure.");
            if (c.ActiveOnBar || Ui.Collecting)
            {
                Num("Taille", c.ActiveSize, 14, 80, v => c.ActiveSize = v);
                Num("Décalage X", c.ActiveX, -300, 300, v => c.ActiveX = v);
                Num("Décalage Y", -c.ActiveY, -100, 100, v => c.ActiveY = -v);
            }
        }

        Ui.EndCard();

        // Sans recharges affichées, leurs réglages ne servent à rien.
        if (c.Visibility != 3 || Ui.Collecting)
        {
            Ui.Card("Pendant la recharge");
            Tog("Balayage", c.Sweep, v => c.Sweep = v);
            Tog("Icône en gris", c.GrayCooling, v => c.GrayCooling = v);
            Num("Opacité", c.CoolingAlpha, 10, 100, v => c.CoolingAlpha = v, format: "%d %%");
            Ui.EndCard();
        }

        Ui.Join();
    }

    private void DrawTrackerJob(CdConfig config)
    {
        if (!cooldownJobChosen && Plugin.Objects.LocalPlayer is { } player)
        {
            cooldownJobChosen = true;
            if (CooldownList.Of(player.ClassJob.RowId).Count > 0) CooldownJob = CooldownList.Job(player.ClassJob.RowId);
        }

        Ui.Card("Sorts suivis");
        Ui.Row("Job");
        if (config.Jobs.ContainsKey(CooldownJob) && Ui.PlaceButton("Liste de départ")) { config.Jobs.Remove(CooldownJob); touched = true; }
        Ui.List(plugin.Data.JobName(CooldownJob), () =>
        {
            foreach (var (id, name, _) in plugin.Data.Jobs())
                if (CooldownList.Job(id) == id && CooldownList.Of(id).Count > 0 && ImGui.Selectable($"{name}##{id}", id == CooldownJob)) CooldownJob = id;
        });
        Ui.EndRow();

        var list = plugin.Cooldowns.AllOf(CooldownJob);
        var sheet = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>();
        var edited = false;
        (int At, int Move)? edit = null;
        for (var i = 0; i < list.Count && !Ui.Collecting; i++)
        {
            var (info, on) = list[i];
            var id = info.At(100);
            if (!sheet.TryGetRow(id, out var row)) continue;
            Ui.Row($"##sort{info.Id}");
            if (Ui.Switch(ref on)) { list[i] = (info, on); edited = true; }
            if (Ui.Order(info.Kind == CdKind.Custom) is { } move) edit = (i, move);
            Ui.FromLeft = true;
            Ui.Picture(Plugin.Textures.GetFromGameIcon(new GameIconLookup(row.Icon)).GetWrapOrEmpty().Handle);
            Ui.Word(row.Name.ExtractText(), on ? Ui.Cream : Ui.Muted);
            Ui.Word($"{CooldownBook.RecastOf(id, 100):0.#} s");
            Ui.EndRow();
        }

        if (edit is { } e)
        {
            var item = list[e.At];
            list.RemoveAt(e.At);
            if (e.Move != 0) list.Insert(Math.Clamp(e.At + e.Move, 0, list.Count), item);
            edited = true;
        }

        Ui.Row("Ajouter un sort");
        Ui.List("Choisir", () =>
        {
            ImGui.SetNextItemWidth(-1);
            ImGui.InputTextWithHint("##cherche", "Rechercher", ref cooldownSearch, 40);
            foreach (var action in plugin.Data.JobActions(CooldownJob))
            {
                // Seulement les sorts qui ont leur propre recharge.
                if (CooldownBook.RecastOf(action.Id, 100) < 10 || list.Any(l => l.Info.Matches(action.Id))) continue;
                if (cooldownSearch.Length > 0 && !GameData.Found(action.Name, cooldownSearch)) continue;
                if (!ImGui.Selectable($"{action.Name}##{action.Id}")) continue;
                list.Add((new CdInfo(action.Id, CdKind.Custom, 0), true));
                edited = true;
            }
        });
        Ui.EndRow();
        Ui.EndCard();

        if (!edited) return;
        config.Jobs[CooldownJob] = list.Select(l => new CdChoice { Id = l.Info.Id, On = l.On }).ToList();
        touched = true;
    }

    // --- Nameplates.
    private void DrawPlatePage(int tab)
    {
        var c = Config.Nameplates;
        c.Ready();
        switch (tab)
        {
            case 0:
                Ui.Split();
                Ui.Card("Barre de vie");
                Num("Largeur", c.Width, 40, 500, v => c.Width = v);
                Num("Hauteur", c.Height, 2, 80, v => c.Height = v);
                Num("Décalage X", c.OffsetX, -200, 200, v => c.OffsetX = v);
                Num("Décalage Y", c.OffsetY, -200, 200, v => c.OffsetY = v);
                One("Fond", c.BackColor, v => c.BackColor = v);
                Texture(c.Texture, v => c.Texture = v);
                Tog("Barre fluide", c.Smooth, v => c.Smooth = v, "La vie glisse vers sa nouvelle valeur.");
                Edge("Bordure", c.Border, v => c.Border = v, c.BorderWidth, 6, v => c.BorderWidth = v, c.BorderColor, v => c.BorderColor = v);
                Ui.EndCard();
                Ui.Card("Quand l'afficher");
                Tog("En combat seulement", c.OnlyInCombat, v => c.OnlyInCombat = v, "Seulement les ennemis déjà en combat.");
                Ui.EndCard();
                ShieldCard(c.Shield, c.ShieldColor, v => c.ShieldColor = v);
                Ui.SecondColumn();
                Ui.Card("Ma cible");
                Num("Taille", c.TargetScale, 50, 250, v => c.TargetScale = v, format: "%d %%");
                Edge("Bordure", c.TargetBorder, v => c.TargetBorder = v, c.TargetBorderWidth, 8, v => c.TargetBorderWidth = v, c.TargetBorderColor, v => c.TargetBorderColor = v);
                Ui.EndCard();
                if (TogCard("Éviter les chevauchements", c.Stack, v => c.Stack = v)) Num("Écart", c.StackGap, 0, 40, v => c.StackGap = v);
                Ui.EndCard();
                if (TogCard("Badges", c.ShowMarker, v => c.ShowMarker = v, "Petites icônes qui montrent que l'ennemi sert à quelque chose."))
                {
                    Tog("ALÉA", c.MarkerFate, v => c.MarkerFate = v);
                    Tog("Rang", c.MarkerRank, v => c.MarkerRank = v, "L'icône que le jeu met devant le nom de l'ennemi.");
                    Tog("Bestiaire", c.MarkerHunt, v => c.MarkerHunt = v, "Ennemi qu'il te reste à vaincre : page en cours de ta classe ou de ta grande compagnie.");
                    Num("Taille", c.MarkerSize, 8, 100, v => c.MarkerSize = v);
                    FramePlacing(c.MarkerPlace ?? FramePlace.Above, v => c.MarkerPlace = v, c.MarkerAlign, v => c.MarkerAlign = v);
                    Num("Décalage X", c.MarkerX, -200, 200, v => c.MarkerX = v);
                    Num("Décalage Y", -c.MarkerY, -200, 200, v => c.MarkerY = -v);
                }

                Ui.EndCard();
                Ui.Join();
                break;
            case 1:
                Ui.Split();
                Ui.Card("Couleurs de base");
                One("En combat", c.Color, v => c.Color = v, "Les conditions, plus bas, passent avant.");
                One("Pas en combat", c.IdleColor, v => c.IdleColor = v);
                Ui.EndCard();
                Ui.SecondColumn();
                PlateSample(c);
                Ui.Join();
                DrawPlateConditions(c.AllRules);
                break;
            case 2:
                Ui.Split();
                Ui.Card("Distance");
                Num("Maximale", c.MaxDistance, 5, 100, v => c.MaxDistance = v, format: "%d m");
                Num("Ma portée", c.Range > 0 ? c.Range : 30, 3, 50, v => c.Range = v, format: "%d m");
                Tog("Toujours à l'écran", c.StayOnScreen, v => c.StayOnScreen = v, "Les ennemis en combat avec moi restent au bord de l'écran quand je ne les vois plus.");
                Ui.EndCard();
                Ui.SecondColumn();
                Ui.Card("Opacité");
                Num("Hors de portée", c.RangeAlpha, 0, 100, v => c.RangeAlpha = v, format: "%d %%");
                Num("Autres que ma cible", c.OtherAlpha, 0, 100, v => c.OtherAlpha = v, format: "%d %%");
                Num("Pas en combat", c.IdleAlpha, 0, 100, v => c.IdleAlpha = v, format: "%d %%");
                Num("Derrière un mur", c.WallAlpha, 0, 100, v => c.WallAlpha = v, "0 : masquée.", "%d %%");
                Ui.EndCard();
                Ui.Join();
                break;
            case 3:
                Ui.Card("Textes");
                TagText("Nom", c.ShowName, v => c.ShowName = v, TextTags.Names, c.NameTag ?? "[nom]", v => c.NameTag = v, c.Name, c.NameAlign, v => c.NameAlign = v);
                Tog("Couper les longs noms", c.CutName, v => c.CutName = v, "Le nom ne dépasse pas la largeur de la barre.");
                TextRow("Niveau", c.ShowLevel, v => c.ShowLevel = v, c.Level!, help: "Collé devant le nom : il le suit quand tu le déplaces.");
                Seg("Écriture du niveau", new[] { "Niv. 100", "100" }, c.LevelShown == "[niveau]" ? 1 : 0, v => c.LevelTag = v == 1 ? "[niveau]" : "Niv. [niveau]");
                TagText("Distance", c.ShowDistance, v => c.ShowDistance = v, TextTags.All, c.DistanceTag ?? "[distance]", v => c.DistanceTag = v, c.Distance, c.DistanceAlign, v => c.DistanceAlign = v);
                TagText("Texte de vie 1", c.ShowPercent, v => c.ShowPercent = v, TextTags.Life, c.PercentShown, v => c.PercentTag = v, c.Percent!, c.PercentAlign, v => c.PercentAlign = v);
                TagText("Texte de vie 2", c.ShowValue, v => c.ShowValue = v, TextTags.Life, c.ValueShown, v => c.ValueTag = v, c.Value!, c.ValueAlign, v => c.ValueAlign = v);
                TagText("Cible de l'ennemi", c.ShowVictim, v => c.ShowVictim = v, TextTags.All, c.VictimTag ?? "[cible]", v => c.VictimTag = v, c.Victim, c.VictimAlign, v => c.VictimAlign = v);
                Ui.EndCard();
                ExtraTexts(c.Texts ??= new List<FrameText>());
                break;
            case 4:
                Ui.Split();
                FrameEffectCard("Débuffs", c.Debuffs!, "Effets négatifs.", true);
                Ui.SecondColumn();
                FrameEffectCard("Buffs", c.Buffs, "Effets positifs de l'ennemi.", true);
                Ui.Join();
                break;
            default:
                Ui.Split();
                if (TogCard("Incantation", c.ShowCast, v => c.ShowCast = v))
                {
                    Num("Hauteur", c.CastHeight, 2, 60, v => c.CastHeight = v);
                    Num("Écart", c.CastGap, 0, 40, v => c.CastGap = v);
                    One("Couleur", c.CastColor, v => c.CastColor = v);
                    One("Interruptible", c.InterruptColor, v => c.InterruptColor = v);
                    One("Fond", c.CastBack ?? c.BackColor, v => c.CastBack = v);
                    Texture(c.CastTexture ?? string.Empty, v => c.CastTexture = v);
                }

                Ui.EndCard();
                Ui.SecondColumn();
                Ui.Card("Textes");
                TagText("Nom du sort", c.ShowCastName, v => c.ShowCastName = v, TextTags.Casts, c.CastTag ?? "[sort]", v => c.CastTag = v, c.Cast, c.CastNameAlign, v => c.CastNameAlign = v);
                TagText("Temps du sort", c.ShowCastTime, v => c.ShowCastTime = v, TextTags.Casts, c.CastTimeTag ?? "[temps]", v => c.CastTimeTag = v, c.CastTime!, c.CastTimeAlign, v => c.CastTimeAlign = v);
                TagText("Cible du sort", c.ShowCastTarget, v => c.ShowCastTarget = v, TextTags.Casts, c.CastTargetTag ?? "[cible:sort]", v => c.CastTargetTag = v, c.CastTarget, c.CastTargetAlign, v => c.CastTargetAlign = v);
                Ui.EndCard();
                if (TogCard("Icône du sort", c.ShowCastIcon, v => c.ShowCastIcon = v))
                {
                    Num("Taille", c.CastIconSize, 8, 150, v => c.CastIconSize = v);
                    Seg("Côté", new[] { "Gauche", "Droite" }, c.CastIconRight ? 1 : 0, v => c.CastIconRight = v == 1);
                    Num("Décalage X", c.CastIconX, -200, 200, v => c.CastIconX = v);
                    Num("Décalage Y", -c.CastIconY, -200, 200, v => c.CastIconY = -v);
                }

                Ui.EndCard();
                Ui.Join();
                break;
        }
    }

    // Aperçu : une nameplate avec les couleurs de base.
    private void PlateSample(NameplateConfig c)
    {
        Ui.Card("Aperçu");
        var at = ImGui.GetCursorScreenPos();
        var size = new Vector2(Ui.Right - at.X, ImGui.GetFrameHeight() * 2.6f);
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(at, at + size, ImGui.GetColorU32(new Vector4(0.42f, 0.44f, 0.36f, 1f)));
        for (var i = 0; i < 2; i++)
        {
            var width = MathF.Min(c.Width, size.X * 0.42f);
            var bar = at + new Vector2(size.X * (0.25f + 0.5f * i) - width / 2, size.Y * 0.55f - c.Height / 2f);
            draw.AddRectFilled(bar, bar + new Vector2(width, c.Height), ImGui.GetColorU32(c.BackColor));
            draw.AddRectFilled(bar, bar + new Vector2(width * 0.7f, c.Height), ImGui.GetColorU32(i == 0 ? c.Color : c.IdleColor));
            if (c.Border) Overlay.PlateBorder(bar, bar + new Vector2(width, c.Height), c.BorderWidth, c.BorderColor, draw);
        }

        ImGui.Dummy(size);
        Ui.EndCard();
    }

    private void DrawPlateConditions(List<PlateRule> rules)
    {
        if (Ui.CardButton("Conditions", "+ Condition", "Pour chaque partie de la nameplate, la première condition vraie donne sa couleur.")) { rules.Add(new PlateRule { Type = PlateRuleType.MyEffect }); touched = true; }
        (int, int)? edit = null;
        var em = ImGui.GetFontSize();
        for (var i = 0; i < rules.Count; i++)
        {
            var rule = rules[i];
            Ui.Row("##regle" + i);
            if (Ui.Order() is { } move) edit = (i, move);
            Ui.List(PlateWho(rule), () => { if (PlateWhoList(rule)) touched = true; }, em * 8.6f, "role");
            Choice(PlateParts, (int)rule.Part, v => rule.Part = (PlatePart)v, em * 6.4f, "partie");
            if (rule.Type is PlateRuleType.Threat or PlateRuleType.HealthBelow or PlateRuleType.MyEffectEnding)
            {
                var value = (int)rule.Value;
                var ending = rule.Type == PlateRuleType.MyEffectEnding;
                if (Ui.Box(ref value, 1, ending ? 60 : 100, ending ? "%d s" : "%d %%")) { rule.Value = value; touched = true; }
            }

            Ui.FromLeft = true;
            Tint(rule.Color, v => rule.Color = v);
            Choice(PlateConditionNames, PlateConditionAt(rule.Type), v => PickPlateCondition(rules, rule, PlateConditions[v].Type), em * 11.5f, "type");
            if (rule.Type is PlateRuleType.MyEffect or PlateRuleType.MyEffectMissing or PlateRuleType.MyEffectEnding or PlateRuleType.AnyEffect)
                Ui.List(rule.Id == 0 ? "N'importe lequel" : Overlay.StatusName(rule.Id), () => { if (PlateEffectList(rule, "N'importe lequel")) touched = true; }, em * 10.5f, "effet");
            if (rule.Type == PlateRuleType.NameContains)
            {
                var text = rule.Text;
                if (Ui.Field(ref text, "Texte", 60, em * 7.5f)) { rule.Text = text; touched = true; }
            }

            Ui.EndRow();
        }

        Reorder(rules, edit);
        Ui.EndCard();
    }

    // --- Journal de combat.
    private void DrawMeterPage()
    {
        Iinact.Draw(plugin.MeterStatus);
        var c = Config;
        Ui.Columns();
        Ui.Card("Apparence");
        Num("Largeur", (int)c.MeterSize.X, 150, 2000, v => { c.MeterSize = c.MeterSize with { X = v }; plugin.Display.MeterResized(); });
        Num("Hauteur", (int)c.MeterSize.Y, 60, 1500, v => { c.MeterSize = c.MeterSize with { Y = v }; plugin.Display.MeterResized(); });
        Num("Opacité du fond", c.MeterOpacity, 0, 100, v => c.MeterOpacity = v, format: "%d %%");
        One("Bordure de la fenêtre", c.MeterWindowBorderColor, v => c.MeterWindowBorderColor = v);
        Ui.EndCard();
        PositionCard("journal");
        Ui.Card("Lignes");
        Num("Hauteur", c.MeterRowHeight, 12, 60, v => c.MeterRowHeight = v);
        Num("Écart", c.MeterRowGap, 0, 10, v => c.MeterRowGap = v);
        Num("Opacité", c.MeterBarOpacity, 10, 100, v => c.MeterBarOpacity = v, "Opacité des barres.", "%d %%");
        One("Fond", c.MeterRowBg, v => c.MeterRowBg = v);
        Texture(c.MeterTexture, v => c.MeterTexture = v);
        Edge("Bordure", c.MeterBorder, v => c.MeterBorder = v, c.MeterBorderWidth, 4, v => c.MeterBorderWidth = v, c.MeterBorderColor, v => c.MeterBorderColor = v);
        Tog("Icône du job", c.MeterJobIcons, v => c.MeterJobIcons = v);
        Tog("Classement", c.MeterShowRank, v => c.MeterShowRank = v, "Numéro devant le nom.");
        Ui.EndCard();

        Ui.SecondColumn();
        Ui.Card("Quand l'afficher");
        VisibleRow(c.MeterCombatOnly, c.MeterCalmOnly, (a, b) => (c.MeterCombatOnly, c.MeterCalmOnly) = (a, b));
        Tog("Affichée", !c.MeterHidden, v => c.MeterHidden = !v, "Le bouton « - » de la fenêtre la cache. Pour la revoir : ce réglage, un clic droit sur le bouton rond, ou /ja degats.");
        Tog("Cacher sans combat", c.MeterHideEmpty, v => c.MeterHideEmpty = v, "Quand il n'y a aucun combat à montrer.");
        Tog("Aperçu", c.MeterPreview, v => c.MeterPreview = v, "Fausses lignes tant que les réglages sont ouverts.");
        Ui.EndCard();

        Ui.Card("Textes");
        MeterText("Barres", "La police, la taille et le contour servent aussi aux menus.", c.MeterShowBarText, v => c.MeterShowBarText = v,
            k => new TextLook { Font = k.MeterFont, Size = k.MeterFontSize, Color = k.MeterTextColor, Outline = k.MeterTextOutline, OutlineWidth = k.MeterTextOutlineWidth, OutlineColor = k.MeterTextOutlineColor },
            l => { c.MeterFont = l.Font; c.MeterFontSize = l.Size; c.MeterTextColor = l.Color; c.MeterTextOutline = l.Outline; c.MeterTextOutlineWidth = l.OutlineWidth; c.MeterTextOutlineColor = l.OutlineColor; });
        MeterText("Titre", string.Empty, c.MeterShowTitle, v => c.MeterShowTitle = v,
            k => new TextLook { Font = k.MeterTitleFont, Size = k.MeterTitleSize, Color = k.MeterTitleColor, Outline = k.MeterTitleOutline, OutlineWidth = k.MeterTitleOutlineWidth, OutlineColor = k.MeterTitleOutlineColor },
            l => { c.MeterTitleFont = l.Font; c.MeterTitleSize = l.Size; c.MeterTitleColor = l.Color; c.MeterTitleOutline = l.Outline; c.MeterTitleOutlineWidth = l.OutlineWidth; c.MeterTitleOutlineColor = l.OutlineColor; });
        MeterText("Temps", string.Empty, c.MeterShowTime, v => c.MeterShowTime = v,
            k => new TextLook { Font = k.MeterTimeFont, Size = k.MeterTimeSize, Color = k.MeterTimeColor, Outline = k.MeterTimeOutline, OutlineWidth = k.MeterTimeOutlineWidth, OutlineColor = k.MeterTimeOutlineColor },
            l => { c.MeterTimeFont = l.Font; c.MeterTimeSize = l.Size; c.MeterTimeColor = l.Color; c.MeterTimeOutline = l.Outline; c.MeterTimeOutlineWidth = l.OutlineWidth; c.MeterTimeOutlineColor = l.OutlineColor; });
        One("Temps combat fini", c.MeterTimeEndedColor, v => c.MeterTimeEndedColor = v);
        Tog("Menus comme les barres", c.MeterMenuLikeBars, v =>
        {
            c.MeterMenuLikeBars = v;
            // Le style propre part de celui des barres.
            if (!v) c.MeterMenuText ??= new CdText { Font = c.MeterFont, Points = c.MeterFontSize, Color = c.MeterTextColor, Outline = c.MeterTextOutline, OutlineWidth = c.MeterTextOutlineWidth, OutlineColor = c.MeterTextOutlineColor };
        }, "Boutons du haut du journal et du journal détaillé (J).");
        if (!c.MeterMenuLikeBars && c.MeterMenuText is { } menu)
            MeterText("Menus", string.Empty, null, null,
                k => new TextLook { Font = k == c ? menu.Font : c.MeterFont, Size = k == c ? menu.Points : c.MeterFontSize, Color = k == c ? menu.Color : c.MeterTextColor, Outline = k == c ? menu.Outline : c.MeterTextOutline, OutlineWidth = k == c ? menu.OutlineWidth : c.MeterTextOutlineWidth, OutlineColor = k == c ? menu.OutlineColor : c.MeterTextOutlineColor },
                l => (menu.Font, menu.Points, menu.Color, menu.Outline, menu.OutlineWidth, menu.OutlineColor) = (l.Font, l.Size, l.Color, l.Outline, l.OutlineWidth, l.OutlineColor));
        Ui.EndCard();
        Ui.Card("Journal détaillé (J)");
        Tog("Couleur par élément", Config.MeterElementColors, v => Config.MeterElementColors = v, "Barres de dégâts colorées selon l'élément : feu, glace, foudre...");
        Ui.EndCard();
        Ui.Join();
    }

    private void MeterText(string label, string help, bool? on, Action<bool>? set, Func<Config, TextLook> of, Action<TextLook> save)
    {
        var look = of(Config);
        (look.Min, look.Max, look.DalamudFont, look.Place) = (10, 40, true, false);
        look.Normal = () => of(new Config());
        if (TextRow(label, on, set, look, help)) save(look);
    }

    // --- Textes flottants.
    private void DrawFlyPage(int tab)
    {
        Ui.Split();
        switch (tab)
        {
            case 0:
                Ui.Card("Dégâts");
                FlyStyle(Config.FlyDamageSize > 0 ? Config.FlyDamageSize : Config.FlySize, v => Config.FlyDamageSize = v, Config.FlyColor);
                Tog("Familier", Config.FlyPets, v => Config.FlyPets = v);
                Tog("Attaques auto", Config.FlyAutoAttacks, v => Config.FlyAutoAttacks = v, "Désactivé : retirées, aussi celles du jeu.");
                Tog("Dégâts sur la durée", Config.FlyTicks, v => Config.FlyTicks = v, "Mes DoT, à chaque tick.");
                FlyMinimum("Cacher sous", Config.FlyMinDamage, 1000, v => Config.FlyMinDamage = v);
                Tog("Aperçu", Config.FlyPreview, v => Config.FlyPreview = v, "Au-dessus de ta cible, tant que les réglages sont ouverts.");
                Ui.EndCard();
                Ui.SecondColumn();
                Ui.Card("Types de coups", "Désactivé : ce type de coup ne s'affiche plus du tout, ni par Jolie-Auras ni par le jeu.");
                TogTint("Normal", Config.FlyShowNormal, v => Config.FlyShowNormal = v, Config.FlyColor, v => Config.FlyColor = v);
                TogTint("Critique", Config.FlyShowCrit, v => Config.FlyShowCrit = v, Config.FlyCritColor, v => Config.FlyCritColor = v);
                TogTint("Coup direct", Config.FlyShowDirect, v => Config.FlyShowDirect = v, Config.FlyDirectColor, v => Config.FlyDirectColor = v);
                TogTint("Critique direct", Config.FlyShowCritDirect, v => Config.FlyShowCritDirect = v, Config.FlyCritDirectColor, v => Config.FlyCritDirectColor = v);
                Ui.EndCard();
                break;
            case 1:
                if (TogCard("Soins", Config.FlyHeals, v => Config.FlyHeals = v, "Tes soins, au-dessus de la personne soignée."))
                {
                    FlyStyle(Config.FlyHealSize > 0 ? Config.FlyHealSize : Config.FlySize, v => Config.FlyHealSize = v, Config.FlyHealColor);
                    One("Couleur", Config.FlyHealColor, v => Config.FlyHealColor = v);
                    Tog("Sur les autres", Config.FlyHealsOnOthers, v => Config.FlyHealsOnOthers = v, "Désactivé : seulement mes soins sur moi.");
                    Tog("Soins sur la durée", Config.FlyHots, v => Config.FlyHots = v, "Mes HoT, à chaque tick.");
                    Tog("Signe +", Config.FlyHealPlus, v => Config.FlyHealPlus = v);
                    FlyMinimum("Cacher sous", Config.FlyMinHeal, 500, v => Config.FlyMinHeal = v);
                }

                Ui.EndCard();
                Ui.SecondColumn();
                Ui.Card("Boucliers");
                TogTint("Bouclier posé", Config.FlyShields, v => Config.FlyShields = v, Config.FlyShieldColor, v => Config.FlyShieldColor = v, "En pourcentage des PV maximum, entre parenthèses. Demande que les soins soient affichés.");
                Ui.EndCard();
                break;
            case 2 when plugin.FlyLink.Here:
                Ui.Card("Apparence", "Contenu, position, animation et peinture. Tes réglages sont les mêmes, seule leur page a changé de place.");
                Ui.Row("Réglée dans Jolie-UI");
                if (Ui.PlaceButton("Ouvrir")) plugin.FlyLink.Open();
                Ui.EndRow();
                Ui.EndCard();
                break;
            case 2:
                Ui.Card("Contenu");
                Num("Taille des critiques", Config.FlyCritSize, 100, 250, v => Config.FlyCritSize = v, format: "%d %%");
                Tog("Chiffres abrégés", Config.FlyShort, v => Config.FlyShort = v, "12,3k");
                Tog("Marques", Config.FlyMarks, v => Config.FlyMarks = v, "! critique, * coup direct, !! les deux.");
                Tog("Icône du sort", Config.FlyIcons, v => Config.FlyIcons = v);
                Pick("Chiffres", Obscure.Names, Config.FlyFace, v => Config.FlyFace = v, "« Obscure » : hauts et étroits, à la peinture usée, à tes couleurs. Les noms des sorts gardent la police choisie.");
                TogTint("Nom du sort", Config.FlyNames, v => Config.FlyNames = v, Config.FlyNameColor, v => Config.FlyNameColor = v);
                Ui.EndCard();
                Ui.SecondColumn();
                Ui.Card("Position");
                Num("Hauteur", Config.FlyHeight, 0, 80, v => Config.FlyHeight = v, "Au-dessus de l'ennemi.");
                Num("Écart", Config.FlyLaneGap, 0, 300, v => Config.FlyLaneGap = v, "Entre deux chiffres simultanés.");
                Num("Décalage X", Config.FlyOffsetX, -300, 300, v => Config.FlyOffsetX = v);
                Num("Décalage Y", -Config.FlyOffsetY, -300, 300, v => Config.FlyOffsetY = -v);
                Num("Zone aléatoire", Config.FlyRandom, 0, 300, v => Config.FlyRandom = v, "0 : toujours au même endroit.");
                Ui.EndCard();
                Ui.Card("Animation");
                Tog("Au moment de l'impact", Config.FlyOnImpact, v => Config.FlyOnImpact = v, "Le chiffre apparaît quand l'animation touche la cible, en même temps que celui du jeu. Éteint : après le délai choisi dessous.");
                Num("Délai", Config.FlyDelay, 0, 20, v => Config.FlyDelay = v, "En dixièmes de seconde, après l'envoi de l'action. Sert quand « Au moment de l'impact » est éteint, et aux dégâts et soins sur la durée.");
                Num("Durée", Config.FlyDuration, 3, 40, v => Config.FlyDuration = v, "En dixièmes de seconde.");
                Num("Montée", Config.FlyRise, 0, 200, v => Config.FlyRise = v);
                Ui.EndCard();
                Ui.Card("Peinture (expérimental)", "Une tache ou des gouttes de peinture giclent derrière le chiffre. Allume « Aperçu », dans la page des dégâts, pour comparer.");
                Pick("Coups normaux", Splash.Names, Config.FlySplash, v => Config.FlySplash = v, "Aussi les coups directs.");
                if (Splash.Colored(Config.FlySplash)) One("Couleur des normaux", Config.FlySplashColor, v => Config.FlySplashColor = v);
                Pick("Coups critiques", Splash.Names, Config.FlySplashCrit, v => Config.FlySplashCrit = v, "Aussi les critiques directs.");
                if (Splash.Colored(Config.FlySplashCrit)) One("Couleur des critiques", Config.FlySplashCritColor, v => Config.FlySplashCritColor = v);
                Pick("Soins", Splash.Names, Config.FlySplashHeal, v => Config.FlySplashHeal = v);
                if (Splash.Colored(Config.FlySplashHeal)) One("Couleur des soins", Config.FlySplashHealColor, v => Config.FlySplashHealColor = v);
                Num("Intensité", Config.FlySplashStrength, 20, 100, v => Config.FlySplashStrength = v, format: "%d %%");
                Num("Largeur", Config.FlySplashWide, 50, 250, v => Config.FlySplashWide = v, "De la peinture. Le chiffre s'étire aussi, plus légèrement.", "%d %%");
                Ui.EndCard();
                if (!Splash.Carved(Config.FlySplash) && !Splash.Carved(Config.FlySplashCrit) && !Splash.Carved(Config.FlySplashHeal)) break;
                Ui.Card("Encre obscure", "Pour les deux styles « Encre obscure ». Les soins gardent leur couleur.");
                Pick("Police", Obscure.Fonts.Select(f => f.Label).ToArray(), Math.Max(0, Array.FindIndex(Obscure.Fonts, f => f.Name == Config.FlyDarkFont)), v => Config.FlyDarkFont = Obscure.Fonts[v].Name);
                One("Texte, coups normaux", Config.FlyDarkColor, v => Config.FlyDarkColor = v);
                One("Texte, critiques", Config.FlyDarkCritColor, v => Config.FlyDarkCritColor = v);
                Num("Opacité du noir", Config.FlyDarkBlack, 0, 100, v => Config.FlyDarkBlack = v, format: "%d %%");
                Num("Opacité du rouge", Config.FlyDarkRed, 0, 100, v => Config.FlyDarkRed = v, format: "%d %%");
                Tog("Critiques agrandis", Config.FlyDarkBig, v => Config.FlyDarkBig = v, "Selon « Taille des critiques ». Éteint : à la taille d'un coup normal.");
                Ui.EndCard();
                break;
            default:
                Ui.Card("Dégâts et soins", "Textes du jeu à cacher.");
                Tog("Chiffres remplacés", Config.FlyHideGame, v => Config.FlyHideGame = v, "Ceux que Jolie-Auras affiche à sa place, dégâts et soins.");
                Tog("DoT et autres dégâts", Config.FlyHideGameDots, v => Config.FlyHideGameDots = v, "Aussi ceux sur moi.");
                Tog("Dégâts que je subis", Config.FlyHideGameTaken, v => Config.FlyHideGameTaken = v);
                Tog("Soins reçus des autres", Config.FlyHideGameHealsTaken, v => Config.FlyHideGameHealsTaken = v);
                Ui.EndCard();
                Ui.SecondColumn();
                Ui.Card("Autres textes");
                Tog("Esquive et raté", Config.FlyHideGameMiss, v => Config.FlyHideGameMiss = v, "« Esquive », « Raté », « Renvoi », « Interrompu »...");
                Tog("Buffs et débuffs", Config.FlyHideGameStatus, v => Config.FlyHideGameStatus = v);
                Tog("Expérience", Config.FlyHideGameExp, v => Config.FlyHideGameExp = v);
                Tog("Gains de PM", Config.FlyHideGameResource, v => Config.FlyHideGameResource = v);
                Ui.EndCard();
                break;
        }

        Ui.Join();
    }

    // Même police et même contour pour les dégâts et les soins ; la taille est propre à chacun. La couleur se règle à part, sur la page.
    private void FlyStyle(int size, Action<int> setSize, Vector4 color)
    {
        var look = new TextLook { Font = Config.FlyFont, Size = size, Min = 10, OwnColor = false, Color = color, Place = false, Outline = Config.FlyOutline, OutlineColor = Config.FlyOutlineColor, OutlineWidth = Config.FlyOutlineWidth };
        look.Normal = () =>
        {
            var k = new Config();
            return new TextLook { Font = k.FlyFont, Size = k.FlySize, Color = color, Outline = k.FlyOutline, OutlineColor = k.FlyOutlineColor, OutlineWidth = k.FlyOutlineWidth };
        };
        if (!TextRow("Texte", null, null, look, "Police et contour communs aux dégâts et aux soins. Les couleurs se règlent par type, sur cette page.")) return;
        if (look.Size != size) setSize(look.Size);
        (Config.FlyFont, Config.FlyOutline, Config.FlyOutlineColor, Config.FlyOutlineWidth) = (look.Font, look.Outline, look.OutlineColor, look.OutlineWidth);
    }

    private void FlyMinimum(string label, int value, int step, Action<int> set)
    {
        if (!Ui.Amount(label, ref value, step, "Montant en dessous duquel le chiffre est caché. 0 : tout est affiché.")) return;
        set(Math.Max(0, value));
        touched = true;
    }
}
