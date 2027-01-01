using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace JolieAuras;

// Pages « Expérimental » : cadres de groupe, de cible, de cible de la cible et de focalisation. Mêmes onglets que les nameplates.
public sealed partial class SettingsWindow
{
    private static readonly string[] FrameTabs = { "Cadre", "Couleurs", "Textes", "Effets", "Incantation" };
    private static readonly (FramePlace Place, string Name)[] FramePlaces =
    {
        (FramePlace.Above, "Au-dessus"), (FramePlace.Below, "En dessous"),
        (FramePlace.LeftTop, "À gauche en haut"), (FramePlace.Left, "À gauche au milieu"), (FramePlace.LeftBottom, "À gauche en bas"),
        (FramePlace.RightTop, "À droite en haut"), (FramePlace.Right, "À droite au milieu"), (FramePlace.RightBottom, "À droite en bas"),
        (FramePlace.InsideTop, "Dedans en haut"), (FramePlace.Inside, "Dedans au milieu"), (FramePlace.InsideBottom, "Dedans en bas"),
    };
    private static readonly string[] FramePlaceNames = FramePlaces.Select(p => p.Name).ToArray();
    private static readonly string[] FrameColors = { "Du job", "Du rôle", "Unie", "Noir" };
    private static readonly string[] LongAligns = { "Gauche", "Centre", "Droite" };

    private static readonly (PlateRuleType Type, string Name)[] FrameConditions =
    {
        (PlateRuleType.Aggro, "A l'aggro"), (PlateRuleType.Dispellable, "Débuff à dissiper"), (PlateRuleType.Dead, "À terre"), (PlateRuleType.HealthBelow, "Vie sous (%)"),
        (PlateRuleType.MyEffect, "Mon effet est posé"), (PlateRuleType.MyEffectMissing, "Mon effet est absent"), (PlateRuleType.MyEffectEnding, "Mon effet finit dans (s)"),
        (PlateRuleType.AnyEffect, "Effet de n'importe qui"), (PlateRuleType.Casting, "Incante"), (PlateRuleType.Interruptible, "Sort interruptible"),
        (PlateRuleType.CastOnMe, "Son sort me vise"), (PlateRuleType.IsTarget, "Est ma cible"), (PlateRuleType.IsFocus, "Est ma focalisation"),
        (PlateRuleType.OutOfRange, "Hors de portée"), (PlateRuleType.NameContains, "Son nom contient"),
    };

    private void DrawFramePage(UnitFrameConfig c, int tab)
    {
        var party = c as PartyFrameConfig;
        RoleCard(c);
        Ui.Columns();
        switch (tab)
        {
            case 0: FrameShape(c, party); break;
            case 1: FrameTints(c); break;
            case 2: FrameTexts(c); break;
            case 3:
                FrameEffectCard("Débuffs", c.Debuffs, "Effets négatifs.");
                Ui.SecondColumn();
                FrameEffectCard("Buffs", c.Buffs, "Effets positifs.");
                break;
            default:
                if (TogCard("Incantation", c.ShowCast, v => c.ShowCast = v))
                {
                    var apart = c == Config.TargetFrame && Config.TargetCast.Enabled;
                    if (c == Config.TargetFrame) Tog("Détachée", apart, v => Config.TargetCast.Enabled = v, "Le cadre ne s'en occupe plus : la barre se règle dans la page « Barre de progression », onglet « Incantation de la cible », et se déplace à la souris.");
                    if (!apart || Ui.Collecting)
                    {
                        Num("Hauteur", c.CastHeight, 2, 60, v => c.CastHeight = v);
                        Num("Écart", c.CastGap, 0, 200, v => c.CastGap = v);
                        One("Couleur", c.CastColor, v => c.CastColor = v);
                        One("Interruptible", c.InterruptColor, v => c.InterruptColor = v);
                        Tog("Icône du sort", c.ShowCastIcon, v => c.ShowCastIcon = v);
                    }
                }

                Ui.EndCard();
                Ui.SecondColumn();
                if (c == Config.TargetFrame && Config.TargetCast.Enabled && !Ui.Collecting) break;
                Ui.Card("Textes");
                TagText("Nom du sort", c.ShowCastName, v => c.ShowCastName = v, TextTags.Casts, c.CastTag ?? "[sort]", v => c.CastTag = v, c.Cast, c.CastNameAlign, v => c.CastNameAlign = v);
                TagText("Temps du sort", c.ShowCastTime, v => c.ShowCastTime = v, TextTags.Casts, c.CastTimeTag ?? "[temps]", v => c.CastTimeTag = v, c.CastTime, c.CastTimeAlign, v => c.CastTimeAlign = v);
                Ui.EndCard();
                break;
        }

        Ui.Join();
        if (tab == 1) DrawFrameConditions(c);
        if (tab == 2) ExtraTexts(c.Texts ??= new List<FrameText>());
    }

    private void FrameShape(UnitFrameConfig c, PartyFrameConfig? party)
    {
        var alliance = c as AllianceFrameConfig;
        if (alliance != null)
        {
            var second = c == Config.AllianceTwo;
            if (Ui.CardButton("Apparence", second ? "Copier Alliance 1" : "Copier le groupe", "Le bouton reprend tous les réglages, sauf la place.")) { c.CopyFrom(second ? Config.AllianceOne : Config.PartyFrames); touched = true; }
        }
        else if (party != null || c == Config.TargetFrame) Ui.Card("Apparence");
        else if (Ui.CardButton("Apparence", "Copier la cible", "Copier la cible : reprend tous les réglages du cadre de cible, sauf sa place."))
        {
            c.CopyFrom(Config.TargetFrame);
            touched = true;
        }

        Num("Largeur", c.Width, 40, 800, v => c.Width = v);
        Num("Hauteur", c.Height, 4, 200, v => c.Height = v);
        Num("Opacité", c.Alpha, 10, 100, v => c.Alpha = v, format: "%d %%");
        Texture(c.Texture, v => c.Texture = v);
        Edge("Bordure", c.Border, v => c.Border = v, c.BorderWidth, 6, v => c.BorderWidth = v, c.BorderColor, v => c.BorderColor = v);
        if (c != Config.TargetFrame && c != Config.PlayerFrame)
            Edge("Bordure de ma cible", c.TargetBorder, v => c.TargetBorder = v, c.TargetBorderWidth, 8, v => c.TargetBorderWidth = v, c.TargetBorderColor, v => c.TargetBorderColor = v);
        Ui.EndCard();

        PositionCard(alliance != null ? c == Config.AllianceOne ? "cadrealliance1" : "cadrealliance2" : party != null ? "cadregroupe" : c == Config.PlayerFrame ? "cadrejoueur" : c == Config.TargetFrame ? "cadrecible" : c == Config.FocusFrame ? "cadrefocus" : "cadrecibledecible");

        if (party != null)
        {
            Ui.Card("Rangement");
            if (alliance == null) Seg("Aperçu", new[] { "4 joueurs", "8 joueurs" }, party.PreviewFour ? 0 : 1, v => party.PreviewFour = v == 0, "Faux groupe, tant que les réglages sont déverrouillés.");
            Seg("Sens", new[] { "En colonne", "En ligne" }, party.Horizontal ? 1 : 0, v => party.Horizontal = v == 1);
            Num(party.Horizontal ? "Par ligne" : "Par colonne", party.PerLine, 1, 8, v => party.PerLine = v);
            Seg(party.Horizontal ? "S'étend vers" : "Joueurs en plus", new[] { "À gauche", "À droite" }, party.Leftward ? 0 : 1, v => party.Leftward = v == 0, party.Horizontal ? string.Empty : "Côté où se mettent les joueurs 5 à 8. Les quatre premiers ne bougent pas.");
            Num("Écart X", party.GapX, 0, 200, v => party.GapX = v);
            Num("Écart Y", party.GapY, 0, 200, v => party.GapY = v);
            Ui.EndCard();
        }

        Ui.SecondColumn();
        Ui.Card("Quand l'afficher");
        VisibleRow(c.CombatOnly, c.CalmOnly, (a, b) => (c.CombatOnly, c.CalmOnly) = (a, b));
        if (c != Config.TargetTargetFrame)
            Tog("Cacher celui du jeu", c.HideGame, v => c.HideGame = v, c == Config.PlayerFrame ? "La barre de PV et de PM." : c == Config.TargetFrame ? "Avec ses effets, son incantation et la cible de la cible." : string.Empty);
        if (party != null && alliance == null) Tog("Hors groupe", party.ShowSolo, v => party.ShowSolo = v, "S'affiche aussi quand je suis seul.");
        if (party != null && alliance == null) Seg("Me montrer", new[] { "Toujours", "Sauf à 4", "Jamais" }, party.HideSelf ? 2 : party.HideSelfFour ? 1 : 0, v => (party.HideSelfFour, party.HideSelf) = (v == 1, v == 2), "Sauf à 4 : caché dans un groupe de 4 joueurs ou moins, affiché à 8.\nJamais : seulement les autres joueurs.\nMes recharges accrochées à ce cadre se cachent avec lui. Quand je suis seul, c'est « Hors groupe » qui décide.");
        Ui.EndCard();

        if (TogCard("Barre de mana", c.ShowMana, v => c.ShowMana = v, "Pour les joueurs."))
        {
            Num("Hauteur", c.ManaHeight, 1, 60, v => c.ManaHeight = v);
            One("Couleur", c.ManaColor, v => c.ManaColor = v);
            Edge("Bordure", c.ManaBorder, v => c.ManaBorder = v, c.ManaBorderWidth, 6, v => c.ManaBorderWidth = v, c.ManaBorderColor, v => c.ManaBorderColor = v);
            Tog("Détachée", c.ManaApart, v => c.ManaApart = v, "Sa propre barre, avec sa largeur et sa place.");
            if (c.ManaApart || Ui.Collecting)
            {
                Num("Largeur", c.ManaWidth, 10, 800, v => c.ManaWidth = v);
                Num("Décalage X", c.ManaX, -300, 300, v => c.ManaX = v);
                Num("Décalage Y", -c.ManaY, -300, 300, v => c.ManaY = -v);
            }

            Tog("Soigneurs seulement", c.ManaHealers, v => c.ManaHealers = v);
        }

        Ui.EndCard();
        if (party != null) PartyOrderCard(party);

        // On n'est jamais loin de soi-même.
        if (c == Config.PlayerFrame && !Ui.Collecting) return;
        Ui.Card("Distance");
        Num("Ma portée", c.Range, 3, 50, v => c.Range = v, format: "%d m");
        Num("Hors de portée", c.RangeAlpha, 10, 100, v => c.RangeAlpha = v, "Opacité du cadre quand il est trop loin.", "%d %%");
        Num("Assombrir hors de portée", c.RangeDark, 0, 100, v => c.RangeDark = v, "Assombrit la barre quand il est trop loin.", "%d %%");
        Ui.EndCard();
    }

    private static readonly string[] PartyRoles = { "Tanks", "Soigneurs", "DPS mêlée", "DPS distance", "DPS magie" };

    private void PartyOrderCard(PartyFrameConfig party)
    {
        if (TogCard("Ranger par rôle", party.SortRoles, v => party.SortRoles = v, "À huit : deux blocs de 4, chaque rôle à la même place dans les deux. À rôle égal, l'ordre de la liste d'équipe du jeu."))
        {
            if (party is not AllianceFrameConfig) Tog("Moi en premier", party.SelfFirst, v => party.SelfFirst = v);
            var roles = party.Roles.ToList();
            (int At, int Move)? edit = null;
            for (var i = 0; i < roles.Count; i++)
            {
                Ui.Row($"{i + 1}. {PartyRoles[(int)roles[i]]}");
                if (Ui.Order(false) is { } move) edit = (i, move);
                Ui.EndRow();
            }

            if (edit is { } e)
            {
                var role = roles[e.At];
                roles.RemoveAt(e.At);
                roles.Insert(Math.Clamp(e.At + e.Move, 0, roles.Count), role);
                party.RoleOrder = roles.ToArray();
                touched = true;
            }
        }

        Ui.EndCard();
    }

    private void FrameTints(UnitFrameConfig c)
    {
        Ui.Card("Joueurs");
        Seg("Couleur", FrameColors, (int)c.ColorMode, v => c.ColorMode = (FrameColor)v);
        if (c.ColorMode == FrameColor.Role || Ui.Collecting)
            Tints("Rôles", string.Empty, ("Tank", c.TankColor, v => c.TankColor = v), ("Soigneur", c.HealerColor, v => c.HealerColor = v), ("DPS", c.DpsColor, v => c.DpsColor = v));
        if (c.ColorMode == FrameColor.Dark || Ui.Collecting)
        {
            One("Barre de vie", c.DarkColor, v => c.DarkColor = v);
            One("Fond", c.DarkBack, v => c.DarkBack = v);
        }

        if (c.ColorMode != FrameColor.Dark || Ui.Collecting) One("Couleur unie", c.FriendColor, v => c.FriendColor = v, "Aussi celle des alliés sans job.");
        Ui.EndCard();
        Ui.SecondColumn();
        if (c.ColorMode != FrameColor.Dark || Ui.Collecting)
        {
            Ui.Card("Autres couleurs");
            if (c is not PartyFrameConfig) One("Ennemi", c.Color, v => c.Color = v);
            One("Fond", c.BackColor, v => c.BackColor = v);
            Ui.EndCard();
        }

        if (c is not PartyFrameConfig party) return;
        Ui.Card("États");
        Ui.Row("Sur une autre carte");
        var away = party.ShowAway;
        if (Ui.Switch(ref away)) { party.ShowAway = away; touched = true; }
        Tint(party.AwayColor, v => party.AwayColor = v);
        Ui.EndRow();
        Ui.Row("Morts", "Cadre de cette couleur avec une tête de mort, puis un ange quand une résurrection est en attente.");
        var dead = party.ShowDead;
        if (Ui.Switch(ref dead)) { party.ShowDead = dead; touched = true; }
        Tint(party.DeadColor, v => party.DeadColor = v);
        Ui.EndRow();
        Ui.EndCard();
    }

    // Une seule fois pour tous les cadres.
    private void DrawSharedFrames()
    {
        var c = Config.AllFrames ??= new FrameShared();
        Ui.Split();
        Ui.Card("Barres");
        Tog("Barre fluide", c.Smooth, v => c.Smooth = v, "La vie et la mana glissent vers leur nouvelle valeur.");
        Edge("Bordure au survol", c.HoverBorder, v => c.HoverBorder = v, c.HoverBorderWidth, 8, v => c.HoverBorderWidth = v, c.HoverBorderColor, v => c.HoverBorderColor = v);
        Tog("Action au survol", c.HoverCast, v => c.HoverCast = v, "L'action que tu lances part sur la personne du cadre sous ta souris, sans changer de cible.\nSi elle ne peut pas la viser, elle part comme d'habitude.\nLes macros <mo> et Redirect marchent toujours, même sans cette option.");
        if (c.HoverCast && !Ui.Collecting && Overlay.RedirectOn) Ui.Note("Attention : Redirect est activé, ses réglages prennent le dessus.", new(1f, 0.75f, 0.35f, 1f));
        Ui.EndCard();
        if (TogCard("Effet à purger", c.Purge, v => c.Purge = v, "Un allié a un débuff que je peux dissiper. Seulement quand je suis soigneur."))
        {
            Seg("Change", new[] { "Bordure", "Barre de vie", "Les deux" }, (int)c.PurgeOn, v => c.PurgeOn = (PurgeMark)v);
            One("Couleur", c.PurgeColor, v => c.PurgeColor = v);
            if (c.PurgeOn != PurgeMark.Health || Ui.Collecting) Num("Épaisseur", c.PurgeWidth, 1, 8, v => c.PurgeWidth = v);
        }

        Ui.EndCard();
        if (TogCard("Prédiction de soins", c.ShowHeals, v => c.ShowHeals = v, "Soins en cours d'incantation, au bout de la vie. Le montant est estimé d'après la puissance du sort, puis corrigé avec les vrais soins de ce soigneur."))
        {
            One("Mes soins", c.MyHealColor, v => c.MyHealColor = v);
            Ui.Row("Soins des autres");
            var others = c.OthersHeals;
            if (Ui.Switch(ref others)) { c.OthersHeals = others; touched = true; }
            Tint(c.OtherHealColor, v => c.OtherHealColor = v);
            Ui.EndRow();
        }

        Ui.EndCard();
        Ui.SecondColumn();
        ShieldCard(c.Shield, c.ShieldColor, v => c.ShieldColor = v);
        Ui.Join();
    }

    private void FrameTexts(UnitFrameConfig c)
    {
        Ui.Card("Textes");
        TagText("Nom", c.ShowName, v => c.ShowName = v, TextTags.Names, c.NameShown, v => c.NameTag = v, c.Name, c.NameAlign, v => c.NameAlign = v);
        TagText("Points de vie", c.ShowHealth, v => c.ShowHealth = v, TextTags.Life, c.HealthShown, v => c.HealthTag = v, c.Health, c.HealthAlign, v => c.HealthAlign = v);
        TagText("Mana", c.ShowManaText, v => c.ShowManaText = v, TextTags.Mana, c.ManaTag ?? "[mana]", v => c.ManaTag = v, c.ManaText, c.ManaAlign, v => c.ManaAlign = v, "Sur la barre de mana.");
        AutoRow("Invulnérable", c.ShowSafe, v => c.ShowSafe = v, c.Safe, c.SafeAlign, v => c.SafeAlign = v, Overlay.SafePoints(new CdText(), c.Height), Overlay.SafeGold, Align.Center,
            "INVULNÉRABLE et le temps qui reste : sur la vie d'un tank protégé par Invincible, Holmgang, Mort-vivant ou Bolide, et sur celle d'un boss que rien ne blesse.",
            () => Tog("Bordure de la même couleur", c.SafeBorder, v => c.SafeBorder = v));
        if (c is AllianceFrameConfig team)
            TagText("Nom de l'équipe", team.ShowTitle, v => team.ShowTitle = v, new[] { ("Alliance A", "Alliance [lettre]"), ("A", "[lettre]") }, team.TitleTag, v => team.TitleTag = v, team.Title, team.TitleAlign, v => team.TitleAlign = v, "Au-dessus de l'équipe. [lettre] : A, B ou C.");
        Ui.EndCard();
        Ui.SecondColumn();
        if (TogCard("Icône du job", c.ShowJob, v => c.ShowJob = v))
        {
            Tog("Sans son carré", c.JobBare, v => c.JobBare = v);
            Num("Taille", c.JobSize, 10, 100, v => c.JobSize = v);
            FramePlacing(c.JobPlace, v => c.JobPlace = v, c.JobAlign, v => c.JobAlign = v);
            Num("Décalage X", c.JobX, -300, 300, v => c.JobX = v);
            Num("Décalage Y", -c.JobY, -300, 300, v => c.JobY = -v);
            if (c is PartyFrameConfig dance and not AllianceFrameConfig)
                TogTint("Partenaire de danse", dance.PartnerPulse, v => dance.PartnerPulse = v, dance.PartnerColor, v => dance.PartnerColor = v, "Danseur : l'icône de job de ton partenaire pulse dans cette couleur.");
        }

        Ui.EndCard();
        if (c is PartyFrameConfig party)
        {
            if (TogCard("Icône du chef de groupe", party.ShowLeader, v => party.ShowLeader = v))
            {
                Num("Taille", party.LeaderSize, 10, 100, v => party.LeaderSize = v);
                FramePlacing(party.LeaderPlace, v => party.LeaderPlace = v, party.LeaderAlign, v => party.LeaderAlign = v);
                Num("Décalage X", party.LeaderX, -300, 300, v => party.LeaderX = v);
                Num("Décalage Y", -party.LeaderY, -300, 300, v => party.LeaderY = -v);
            }

            Ui.EndCard();
            if (TogCard("Icône de cinématique", party.ShowScene, v => party.ShowScene = v, "Sur un membre qui regarde une cinématique. Le jeu ne le dit que des joueurs chargés autour de toi."))
            {
                Num("Taille", party.SceneSize, 10, 100, v => party.SceneSize = v);
                Num("Assombrir la barre", party.SceneDark, 0, 100, v => party.SceneDark = v, format: "%d %%");
                FramePlacing(party.ScenePlace, v => party.ScenePlace = v, party.SceneAlign, v => party.SceneAlign = v);
                Num("Décalage X", party.SceneX, -300, 300, v => party.SceneX = v);
                Num("Décalage Y", -party.SceneY, -300, 300, v => party.SceneY = -v);
            }

            Ui.EndCard();
        }
    }

    // La même pour les cadres et les nameplates.
    private void ShieldCard(ShieldLook s, Vector4 color, Action<Vector4> setColor)
    {
        if (TogCard("Bouclier", s.Show, v => s.Show = v))
        {
            One("Couleur", color, setColor);
            Texture(s.Texture, v => s.Texture = v);
            Pick("Place", new[] { "À la suite de la vie", "Depuis la gauche", "Depuis la droite" }, (int)s.Place, v => s.Place = (ShieldPlace)v);
            if (s.Place == ShieldPlace.AfterLife || Ui.Collecting)
                TogTint("Surbouclier", s.Over, v => s.Over = v, s.OverColor ?? color, v => s.OverColor = v, "La part du bouclier qui dépasse la vie maximum, par-dessus la vie.");
            Num("Hauteur", s.Height, 10, 100, v => s.Height = v, "Part de la hauteur de la barre.", "%d %%");
            if (s.Height < 100 || Ui.Collecting)
                Seg("Position", new[] { "Haut", "Milieu", "Bas" }, Math.Max(0, Array.IndexOf(CdAlignValues, s.Side)), v => s.Side = CdAlignValues[v]);
            Edge("Bordure", s.Border, v => s.Border = v, s.BorderWidth, 6, v => s.BorderWidth = v, s.BorderColor, v => s.BorderColor = v);
        }

        Ui.EndCard();
    }

    private void FramePlacing(FramePlace place, Action<FramePlace> setPlace, Align align, Action<Align> setAlign)
    {
        Pick("Ancrage", FramePlaceNames, Math.Max(0, Array.FindIndex(FramePlaces, p => p.Place == place)), v => setPlace(FramePlaces[v].Place));
        // À gauche et à droite, toujours contre le cadre.
        if (place is not (FramePlace.Left or FramePlace.LeftTop or FramePlace.LeftBottom or FramePlace.Right or FramePlace.RightTop or FramePlace.RightBottom) || Ui.Collecting)
            Seg("Alignement", LongAligns, Math.Max(0, Array.IndexOf(CdAlignValues, align)), v => setAlign(CdAlignValues[v]));
    }

    private void FrameEffectCard(string title, FrameEffects e, string help, bool plate = false)
    {
        if (TogCard(title, e.Show, v => e.Show = v, help))
        {
            Num("Taille", e.Size, 10, 100, v => e.Size = v);
            Num("Écart", e.Gap, 0, 30, v => e.Gap = v);
            if (!plate) Tog("Déplacer à part", e.Apart, v => e.Apart = v, "Sinon, en rangée au-dessus du cadre.\nCoché : déverrouille pour les déplacer à la souris.");
            if (plate || e.Apart || Ui.Collecting)
            {
                var far = plate ? 300 : 2000;
                FramePlacing(e.Place, v => e.Place = v, e.Align, v => e.Align = v);
                Num("Décalage X", e.X, -far, far, v => e.X = v);
                Num("Décalage Y", -e.Y, -far, far, v => e.Y = -v);
            }

            Edge("Bordure", e.Border, v => e.Border = v, e.BorderWidth, 6, v => e.BorderWidth = v, e.BorderColor, v => e.BorderColor = v);
            Num("Nombre maximum", e.Max, 1, 30, v => e.Max = v);
            Tog("Seulement les miens", e.OnlyMine, v => e.OnlyMine = v);
            if (!plate) Tog("À dissiper seulement", e.OnlyDispel, v => e.OnlyDispel = v);
            Tog("Cacher les permanents", e.HidePermanent, v => e.HidePermanent = v, "Postures, nourriture : effets sans durée ou de plus de dix minutes.");
            TextRow("Temps", e.ShowTime, v => e.ShowTime = v, e.Time);
            StacksRow(e.ShowStacks, v => e.ShowStacks = v, e.Stacks, e.StacksAlign, v => e.StacksAlign = v, e.Size);
            EndingRow(e.Low, v => e.Low = v, e.LowColor, v => e.LowColor = v);
        }

        Ui.EndCard();
    }

    private void DrawFrameConditions(UnitFrameConfig c)
    {
        var rules = c.AllRules;
        if (Ui.CardButton("Conditions", "+ Condition", "Pour chaque partie du cadre, la première condition vraie donne sa couleur.\nLe rôle ou le job est celui de la personne affichée ; sur un ennemi, c'est le mien.")) { rules.Add(new PlateRule { Type = PlateRuleType.MyEffect }); touched = true; }
        (int, int)? edit = null;
        var em = ImGui.GetFontSize();
        var names = FrameConditions.Select(f => f.Name).ToArray();
        for (var i = 0; i < rules.Count; i++)
        {
            var rule = rules[i];
            Ui.Row("##regle" + i);
            if (Ui.Order() is { } move) edit = (i, move);
            Ui.List(PlateWho(rule), () => { if (PlateWhoList(rule)) touched = true; }, em * 8.6f, "role");
            Choice(PlateParts, (int)rule.Part, v => rule.Part = (PlatePart)v, em * 6.4f, "partie");
            if (rule.Type is PlateRuleType.HealthBelow or PlateRuleType.MyEffectEnding)
            {
                var value = (int)rule.Value;
                var ending = rule.Type == PlateRuleType.MyEffectEnding;
                if (Ui.Box(ref value, 1, ending ? 60 : 100, ending ? "%d s" : "%d %%")) { rule.Value = value; touched = true; }
            }

            Ui.FromLeft = true;
            Tint(rule.Color, v => rule.Color = v);
            Choice(names, Math.Max(0, Array.FindIndex(FrameConditions, f => f.Type == rule.Type)), v =>
            {
                rule.Type = FrameConditions[v].Type;
                rule.Value = rule.Type == PlateRuleType.MyEffectEnding ? 5 : 30;
            }, em * 11.5f, "type");
            if (rule.Type is PlateRuleType.MyEffect or PlateRuleType.MyEffectMissing or PlateRuleType.MyEffectEnding or PlateRuleType.AnyEffect)
                Ui.List(rule.Id == 0 ? "N'importe lequel" : Overlay.StatusName(rule.Id), () => { if (PlateEffectList(rule, "N'importe lequel", true)) touched = true; }, em * 10.5f, "effet");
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
}
