using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mountain
{
    /// <summary>
    /// Modern UI Toolkit wardrobe: freeride fit and cuts, paid shop palettes and free colour
    /// swatches, headwear/gaiter/backpack, body proportions, skin tone, skis and snowboard —
    /// previewed live on WardrobeStage beside the translucent alpine left panel.
    /// </summary>
    public partial class GameMenu
    {
        enum Rack { Style, Colors, Character, Skis, Board }

        Rack rack = Rack.Style;
        bool wardrobeFromShop;
        bool customColorMode;
        bool fabricPrintMode;
        int colorChannel;           // 0 jacket, 1 pants, 2 accent
        int printChannel;           // 0 jacket, 1 pants
        string wardrobeSays = "";
        int wardrobeFocus = -1;

        public static void OpenWardrobe()
        {
            if (!instance || instance.page != Page.Closed) return;
            instance.wardrobeFromShop = true;
            instance.wardrobeSays = "";
            instance.Open(Page.Wardrobe);
        }

        void LeaveWardrobe()
        {
            if (wardrobeFromShop) Close();
            else Show(Page.Pause);
        }

        int BuildWardrobe()
        {
            var look = FindAnyObjectByType<RiderMotor>()?.GetComponent<RiderLook>();
            int initialFocus = 0;

            var card = new VisualElement();
            card.AddToClassList("alpine-card");
            card.style.position = Position.Absolute;
            card.style.left = 48;
            card.style.top = 42;
            card.style.bottom = 82;
            card.style.width = 620;
            card.style.paddingTop = 22;
            card.style.paddingBottom = 18;
            card.style.paddingLeft = 24;
            card.style.paddingRight = 24;
            card.style.justifyContent = Justify.SpaceBetween;
            TrackPointerSurface(card);
            pageHost.Add(card);

            var top = new VisualElement();
            card.Add(top);

            // Header: title + snow coins pill.
            var headRow = new VisualElement();
            headRow.style.flexDirection = FlexDirection.Row;
            headRow.style.justifyContent = Justify.SpaceBetween;
            headRow.style.alignItems = Align.Center;
            headRow.style.marginBottom = 10;
            top.Add(headRow);

            var title = UiToolkitHost.UseDisplayFont(new Label(GameSettings.T("GARDIROP", "WARDROBE")), extraBold: true);
            title.AddToClassList("screen-title");
            title.style.fontSize = 48;
            headRow.Add(title);

            var coinPill = new VisualElement();
            coinPill.AddToClassList("piste-pill");
            var coinDot = new VisualElement { pickingMode = PickingMode.Ignore };
            coinDot.AddToClassList("piste-dot");
            coinDot.style.backgroundColor = AlpinePalette.Orange;
            coinPill.Add(coinDot);
            var coinLbl = UiToolkitHost.UseDisplayFont(new Label(GameSettings.T($"{UiKit.FormatNumber(Wallet.Coins)} KAR PARASI", $"{UiKit.FormatNumber(Wallet.Coins)} COINS")));
            coinLbl.style.fontSize = 20;
            coinLbl.style.color = AlpinePalette.Snow;
            coinPill.Add(coinLbl);
            headRow.Add(coinPill);

            if (!look)
            {
                var backBtn = MakeActionButton(GameSettings.T("Geri", "Back"), LeaveWardrobe, primary: true);
                top.Add(backBtn);
                RegisterFocus(backBtn, "action-btn--focused", LeaveWardrobe);
                return 0;
            }

            // Category tab strip.
            var tabStrip = new VisualElement();
            tabStrip.style.flexDirection = FlexDirection.Row;
            tabStrip.style.marginBottom = 14;
            top.Add(tabStrip);

            var names = new[]
            {
                GameSettings.T("Kıyafet", "Style"),
                GameSettings.T("Renk", "Colors"),
                GameSettings.T("Karakter", "Body"),
                GameSettings.T("Kayak", "Skis"),
                "Board"
            };
            for (int i = 0; i < names.Length; i++)
            {
                var which = (Rack)i;
                bool active = which == rack;
                var tab = new VisualElement();
                tab.AddToClassList("wardrobe-choice");
                if (active) tab.AddToClassList("wardrobe-choice--active");
                if (i == names.Length - 1) tab.style.marginRight = 0;
                tab.style.height = 42;
                var tl = UiToolkitHost.UseDisplayFont(new Label(names[i]));
                tl.AddToClassList("wardrobe-choice__label");
                tl.style.fontSize = 20;
                tl.pickingMode = PickingMode.Ignore;
                tab.Add(tl);

                Action pick = () =>
                {
                    rack = which;
                    wardrobeSays = "";
                    wardrobeFocus = -1;
                    if (which == Rack.Colors)
                    {
                        fabricPrintMode = false;
                        customColorMode = look.Style.UseCustomColors;
                    }
                    UiAudio.Play(UiAudio.Cue.Tab);
                    suppressNextTransition = true;
                    BuildPage();
                };
                tab.RegisterCallback<ClickEvent>(_ => pick());
                int idx = RegisterFocus(tab, "wardrobe-tile--focused", pick);
                if (active && wardrobeFocus < 0) initialFocus = idx;
                tabStrip.Add(tab);
            }

            WardrobeStage.Open(rack == Rack.Skis ? WardrobeStage.Showing.Skis
                             : rack == Rack.Board ? WardrobeStage.Showing.Board
                             : WardrobeStage.Showing.Rider);

            var content = new VisualElement();
            top.Add(content);

            switch (rack)
            {
                case Rack.Style:
                    BuildStyleRack(content, look, ref initialFocus);
                    break;
                case Rack.Colors:
                    BuildColorsRack(content, look, ref initialFocus);
                    break;
                case Rack.Character:
                    BuildCharacterRack(content, look, ref initialFocus);
                    break;
                default:
                    BuildGearRack(content, look, rack == Rack.Board, ref initialFocus);
                    break;
            }

            // Bottom area: error/status notice + Done button.
            var bottom = new VisualElement();
            card.Add(bottom);

            if (!string.IsNullOrEmpty(wardrobeSays))
            {
                var warn = new Label(wardrobeSays);
                warn.style.fontSize = 16;
                warn.style.color = AlpinePalette.RedPiste;
                warn.style.marginBottom = 8;
                warn.style.whiteSpace = WhiteSpace.Normal;
                bottom.Add(warn);
            }

            var doneBtn = MakeActionButton(GameSettings.T("Tamam", "Done"), LeaveWardrobe, primary: true);
            doneBtn.style.width = Length.Percent(100);
            bottom.Add(doneBtn);
            RegisterFocus(doneBtn, "action-btn--focused", LeaveWardrobe);

            // Live 3D preview caption centered under the rider (right side of screen).
            var stageHint = new VisualElement { pickingMode = PickingMode.Ignore };
            stageHint.style.position = Position.Absolute;
            stageHint.style.left = 720;
            stageHint.style.right = 48;
            stageHint.style.bottom = 78;
            stageHint.style.alignItems = Align.Center;
            pageHost.Add(stageHint);

            var stageSub = new Label(GameSettings.T("Sürükle veya Q / E: döndür  ·  Tekerlek: yakınlaştır",
                                                    "Drag or Q / E: rotate  ·  Wheel: zoom"));
            stageSub.style.fontSize = 16;
            stageSub.style.color = AlpinePalette.Ice;
            stageSub.style.textShadow = new TextShadow { offset = new Vector2(0f, 1f), blurRadius = 4f, color = new Color(0f, 0f, 0f, 0.7f) };
            stageHint.Add(stageSub);

            return initialFocus;
        }

        // ---------- Style (7 compact rows: fit, top, pants, headwear, gaiter, backpack) ----------

        void BuildStyleRack(VisualElement parent, RiderLook look, ref int initialFocus)
        {
            var s = look.Style;
            var fitOptions = new[]
            {
                GameSettings.T("Dar", "Tight"),
                GameSettings.T("Normal", "Regular"),
                GameSettings.T("Bol", "Baggy"),
                GameSettings.T("Çok bol", "Oversized")
            };

            WardrobeChoiceRow(parent,
                GameSettings.T("Üst tip", "Top"),
                new[] { GameSettings.T("Mont", "Jacket"), GameSettings.T("Kapüşonlu", "Hoodie"), GameSettings.T("Uzun tişört", "Tall tee") },
                (int)s.Top, 100,
                idx => { var n = look.Style; n.Top = (TopStyle)idx; look.SetStyle(n); },
                ref initialFocus);

            WardrobeChoiceRow(parent,
                GameSettings.T("Üst kalıp", "Top fit"),
                fitOptions,
                (int)s.JacketFit, 200,
                idx => { var n = look.Style; n.JacketFit = (ClothingFit)idx; look.SetStyle(n); },
                ref initialFocus);

            WardrobeChoiceRow(parent,
                GameSettings.T("Pantolon", "Pants"),
                new[] { GameSettings.T("Düz", "Straight"), GameSettings.T("Bol", "Baggy"), GameSettings.T("Kargo", "Cargo") },
                (int)s.Pants, 300,
                idx => { var n = look.Style; n.Pants = (PantsStyle)idx; look.SetStyle(n); },
                ref initialFocus);

            WardrobeChoiceRow(parent,
                GameSettings.T("Alt kalıp", "Pants fit"),
                fitOptions,
                (int)s.PantsFit, 400,
                idx => { var n = look.Style; n.PantsFit = (ClothingFit)idx; look.SetStyle(n); },
                ref initialFocus);

            var headwearOrder = new[] { HeadwearStyle.Helmet, HeadwearStyle.Beanie, HeadwearStyle.PomBeanie, HeadwearStyle.None };
            WardrobeChoiceRow(parent,
                GameSettings.T("Başlık", "Headwear"),
                new[] { GameSettings.T("Kask", "Helmet"), GameSettings.T("Bere", "Beanie"), GameSettings.T("Ponponlu", "Pom"), GameSettings.T("Yok", "None") },
                Array.IndexOf(headwearOrder, s.Headwear), 500,
                idx => { var n = look.Style; n.Headwear = headwearOrder[Mathf.Clamp(idx, 0, headwearOrder.Length - 1)]; look.SetStyle(n); },
                ref initialFocus);

            WardrobeChoiceRow(parent,
                GameSettings.T("Boyunluk", "Neck gaiter"),
                new[] { GameSettings.T("Yok", "Off"), GameSettings.T("Var", "On") },
                s.NeckGaiter ? 1 : 0, 600,
                idx => { var n = look.Style; n.NeckGaiter = idx == 1; look.SetStyle(n); },
                ref initialFocus);

            WardrobeChoiceRow(parent,
                GameSettings.T("Sırt çantası", "Backpack"),
                new[] { GameSettings.T("Yok", "Off"), GameSettings.T("Var", "On") },
                s.Backpack ? 1 : 0, 700,
                idx => { var n = look.Style; n.Backpack = idx == 1; look.SetStyle(n); },
                ref initialFocus);
        }

        // ---------- Colors (Shop Palettes + Free 16-Swatch Grid) ----------

        void BuildColorsRack(VisualElement parent, RiderLook look, ref int initialFocus)
        {
            var modeRow = new VisualElement();
            modeRow.style.flexDirection = FlexDirection.Row;
            modeRow.style.marginBottom = 12;
            parent.Add(modeRow);

            WardrobeSegmentBtn(modeRow, GameSettings.T("Takımlar (Mağaza)", "Sets (Shop)"), !customColorMode && !fabricPrintMode, 600, () =>
            {
                customColorMode = false;
                fabricPrintMode = false;
                wardrobeSays = "";
                wardrobeFocus = 600;
                suppressNextTransition = true;
                BuildPage();
            }, ref initialFocus, isLast: false);

            WardrobeSegmentBtn(modeRow, GameSettings.T("Özel Renkler", "Swatches"), customColorMode && !fabricPrintMode, 601, () =>
            {
                customColorMode = true;
                fabricPrintMode = false;
                wardrobeSays = "";
                wardrobeFocus = 601;
                suppressNextTransition = true;
                BuildPage();
            }, ref initialFocus, isLast: false);

            WardrobeSegmentBtn(modeRow, GameSettings.T("Desenler", "Prints"), fabricPrintMode, 602, () =>
            {
                fabricPrintMode = true;
                wardrobeSays = "";
                wardrobeFocus = 602;
                suppressNextTransition = true;
                BuildPage();
            }, ref initialFocus, isLast: true);

            if (fabricPrintMode)
            {
                BuildPrintsGrid(parent, look, ref initialFocus);
                return;
            }

            if (!customColorMode)
            {
                bool usingPalette = !look.Style.UseCustomColors && look.Style.JacketPrint == 0 && look.Style.PantsPrint == 0;
                var grid = WrapGrid(parent);
                for (int i = 0; i < RiderLook.Palettes.Length; i++)
                {
                    int index = i;
                    var palette = RiderLook.Palettes[i];
                    bool worn = usingPalette && look.Palette == i;
                    var set = i == 0 ? RiderLook.Own[look.Current % 2] : palette;

                    var tile = MakeWardrobeTile(grid, FourAcross, 96, worn, index,
                        () => Choose(index, look.Owns(index), palette.price, () => look.Dress(index)),
                        ref initialFocus);

                    var strip = new VisualElement { pickingMode = PickingMode.Ignore };
                    strip.style.flexDirection = FlexDirection.Row;
                    strip.style.width = Length.Percent(100);
                    strip.style.height = 38;
                    UiToolkitHost.SetRadius(strip, 6);
                    strip.style.overflow = Overflow.Hidden;
                    tile.Add(strip);

                    if (set.cut > 0) ColorSwatchBand(strip, set.second, 20f);
                    ColorSwatchBand(strip, set.jacket, set.cut > 0 ? 38f : 58f);
                    ColorSwatchBand(strip, set.accent, 12f);
                    ColorSwatchBand(strip, set.pants, 30f);

                    var nl = UiToolkitHost.UseBodyBold(new Label(SignTranslations.Localize(palette.name)));
                    nl.style.fontSize = 14;
                    nl.style.color = AlpinePalette.Snow;
                    nl.style.unityTextAlign = TextAnchor.MiddleCenter;
                    nl.pickingMode = PickingMode.Ignore;
                    tile.Add(nl);

                    var tl = new Label(Tag(worn, look.Owns(i), palette.price));
                    if (!look.Owns(i)) Lock(tile, tl, RiderLevel.ForPrice(palette.price));
                    tl.style.fontSize = 13;
                    tl.style.color = worn ? AlpinePalette.Orange : AlpinePalette.Ice;
                    tl.style.unityTextAlign = TextAnchor.MiddleCenter;
                    tl.pickingMode = PickingMode.Ignore;
                    tile.Add(tl);
                }
                return;
            }

            // Free 3-channel custom swatches.
            var style = look.Style;
            var chRow = new VisualElement();
            chRow.style.flexDirection = FlexDirection.Row;
            chRow.style.marginBottom = 10;
            parent.Add(chRow);

            var chLabels = new[]
            {
                GameSettings.T("Üst / Mont", "Jacket"),
                GameSettings.T("Pantolon", "Pants"),
                GameSettings.T("Detay / Bere", "Accent")
            };
            var activeCols = new[]
            {
                RiderLook.Swatches[style.JacketSwatch].color,
                RiderLook.Swatches[style.PantsSwatch].color,
                RiderLook.Swatches[style.AccentSwatch].color
            };

            for (int c = 0; c < 3; c++)
            {
                int ch = c;
                var btn = WardrobeSegmentBtn(chRow, chLabels[c], colorChannel == c, 610 + c, () =>
                {
                    colorChannel = ch;
                    wardrobeFocus = 610 + ch;
                    suppressNextTransition = true;
                    BuildPage();
                }, ref initialFocus, isLast: c == 2);
                btn.style.flexDirection = FlexDirection.Row;
                var dot = new VisualElement { pickingMode = PickingMode.Ignore };
                dot.style.width = 14;
                dot.style.height = 14;
                UiToolkitHost.SetRadius(dot, 4);
                dot.style.backgroundColor = activeCols[c];
                dot.style.marginRight = 8;
                UiToolkitHost.SetBorder(dot, 1, new Color(1f, 1f, 1f, 0.4f));
                btn.Insert(0, dot);
            }

            int currentSwatch = colorChannel == 0 ? style.JacketSwatch
                              : colorChannel == 1 ? style.PantsSwatch : style.AccentSwatch;
            var swatchGrid = WrapGrid(parent);
            for (int i = 0; i < RiderLook.Swatches.Length; i++)
            {
                int sw = i;
                var entry = RiderLook.Swatches[i];
                bool printed = colorChannel == 0 ? style.JacketPrint > 0 : colorChannel == 1 && style.PantsPrint > 0;
                bool chosen = style.UseCustomColors && !printed && currentSwatch == i;
                var tile = MakeWardrobeTile(swatchGrid, FourAcross, 72, chosen, 700 + sw, () =>
                {
                    var next = look.Style;
                    if (!next.UseCustomColors)
                    {
                        SeedSwatchesFromWorn(look, ref next);
                        next.UseCustomColors = true;
                    }
                    // A print hides the colour under it: picking a colour takes the print off.
                    if (colorChannel == 0) { next.JacketSwatch = (byte)sw; next.JacketPrint = 0; }
                    else if (colorChannel == 1) { next.PantsSwatch = (byte)sw; next.PantsPrint = 0; }
                    else next.AccentSwatch = (byte)sw;
                    look.SetStyle(next);
                    wardrobeFocus = 700 + sw;
                    suppressNextTransition = true;
                    BuildPage();
                }, ref initialFocus);

                var swatch = new VisualElement { pickingMode = PickingMode.Ignore };
                swatch.style.width = Length.Percent(100);
                swatch.style.height = 36;
                UiToolkitHost.SetRadius(swatch, 6);
                swatch.style.backgroundColor = entry.color;
                tile.Add(swatch);

                var lbl = new Label(GameSettings.T(entry.name, entry.en));
                lbl.style.fontSize = 14;
                lbl.style.color = chosen ? AlpinePalette.Orange : AlpinePalette.Snow;
                lbl.pickingMode = PickingMode.Ignore;
                tile.Add(lbl);
            }
        }

        static void SeedSwatchesFromWorn(RiderLook look, ref RiderStyle next)
        {
            Color jCol, pCol, aCol;
            if (look.Palette > 0 && look.Palette < RiderLook.Palettes.Length)
            {
                var p = RiderLook.Palettes[look.Palette];
                jCol = p.jacket; pCol = p.pants; aCol = p.accent;
            }
            else if (look.outfits != null && look.Current < look.outfits.Length)
            {
                var o = look.outfits[look.Current];
                jCol = o.jacket && o.jacket.HasProperty("_BaseColor") ? o.jacket.GetColor("_BaseColor") : RiderLook.Swatches[5].color;
                pCol = o.pants && o.pants.HasProperty("_BaseColor") ? o.pants.GetColor("_BaseColor") : RiderLook.Swatches[3].color;
                aCol = o.accent && o.accent.HasProperty("_BaseColor") ? o.accent.GetColor("_BaseColor") : RiderLook.Swatches[0].color;
            }
            else return;
            next.JacketSwatch = RiderLook.NearestSwatch(jCol);
            next.PantsSwatch = RiderLook.NearestSwatch(pCol);
            next.AccentSwatch = RiderLook.NearestSwatch(aCol);
        }

        void BuildPrintsGrid(VisualElement parent, RiderLook look, ref int initialFocus)
        {
            var style = look.Style;
            var chRow = new VisualElement();
            chRow.style.flexDirection = FlexDirection.Row;
            chRow.style.marginBottom = 10;
            parent.Add(chRow);

            var chLabels = new[]
            {
                GameSettings.T("Üst / Mont", "Jacket"),
                GameSettings.T("Pantolon", "Pants")
            };
            for (int c = 0; c < 2; c++)
            {
                int ch = c;
                WardrobeSegmentBtn(chRow, chLabels[c], printChannel == c, 630 + c, () =>
                {
                    printChannel = ch;
                    wardrobeFocus = 630 + ch;
                    suppressNextTransition = true;
                    BuildPage();
                }, ref initialFocus, isLast: c == 1);
            }

            int activePrint = printChannel == 0 ? style.JacketPrint : style.PantsPrint;
            var grid = WrapGrid(parent);
            for (int i = 0; i < FabricPrints.All.Length; i++)
            {
                int idx = i;
                var entry = FabricPrints.All[i];
                bool chosen = activePrint == i;
                int opens = chosen ? 1 : RiderLevel.ForPrint(idx);
                var tile = MakeWardrobeTile(grid, FourAcross, 78, chosen, 740 + idx, () =>
                {
                    if (TooSoon(opens, 740 + idx)) return;
                    var next = look.Style;
                    if (printChannel == 0) next.JacketPrint = (byte)idx;
                    else next.PantsPrint = (byte)idx;
                    look.SetStyle(next);
                    wardrobeFocus = 740 + idx;
                    suppressNextTransition = true;
                    BuildPage();
                }, ref initialFocus);

                var preview = new VisualElement { pickingMode = PickingMode.Ignore };
                preview.style.width = Length.Percent(100);
                preview.style.height = 40;
                UiToolkitHost.SetRadius(preview, 6);
                preview.style.backgroundColor = entry.PreviewColor;
                var tex = FabricPrints.Albedo(idx);
                if (tex)
                {
                    preview.style.backgroundImage = new StyleBackground(tex);
                    preview.style.unityBackgroundScaleMode = ScaleMode.ScaleAndCrop;
                }
                tile.Add(preview);

                var lbl = new Label(GameSettings.T(entry.NameTr, entry.NameEn));
                Lock(tile, lbl, opens);
                lbl.style.fontSize = 13;
                lbl.style.color = chosen ? AlpinePalette.Orange : AlpinePalette.Snow;
                lbl.style.unityTextAlign = TextAnchor.MiddleCenter;
                lbl.pickingMode = PickingMode.Ignore;
                tile.Add(lbl);
            }
        }

        // ---------- Character (figure, height, build, skin tone) ----------

        void BuildCharacterRack(VisualElement parent, RiderLook look, ref int initialFocus)
        {
            var figRow = new VisualElement();
            figRow.style.flexDirection = FlexDirection.Row;
            figRow.style.marginBottom = 14;
            parent.Add(figRow);

            for (int i = 0; i < look.outfits.Length; i++)
            {
                int index = i;
                bool chosen = look.Current == i;
                var tile = MakeWardrobeTile(figRow, 276, 74, chosen, 800 + index, () =>
                {
                    look.Choose(index);
                    wardrobeFocus = 800 + index;
                    suppressNextTransition = true;
                    BuildPage();
                }, ref initialFocus);
                tile.style.flexGrow = 1;
                tile.style.marginRight = i == look.outfits.Length - 1 ? 0 : 10;
                tile.style.justifyContent = Justify.Center;

                var nl = UiToolkitHost.UseDisplayFont(new Label(GameSettings.T(look.outfits[i].name, i == 0 ? "Man" : "Woman")));
                nl.style.fontSize = 26;
                nl.style.color = AlpinePalette.Snow;
                nl.pickingMode = PickingMode.Ignore;
                tile.Add(nl);

                if (chosen)
                {
                    var sl = new Label(GameSettings.T("seçili", "selected"));
                    sl.style.fontSize = 14;
                    sl.style.color = AlpinePalette.Orange;
                    sl.pickingMode = PickingMode.Ignore;
                    tile.Add(sl);
                }
            }

            WardrobeSliderRow(parent,
                GameSettings.T("Boy", "Height"),
                RiderStyle.MinHeight, RiderStyle.MaxHeight, 0.02f,
                () => look.Style.Height,
                v => { var n = look.Style; n.Height = v; look.SetStyle(n); },
                v => $"{Mathf.RoundToInt(v * 180f)} cm");

            WardrobeSliderRow(parent,
                GameSettings.T("Yapı", "Build"),
                0f, 1f, 0.05f,
                () => look.Style.Build,
                v => { var n = look.Style; n.Build = v; look.SetStyle(n); },
                v => v < 0.33f ? GameSettings.T("İnce", "Slim")
                   : v > 0.67f ? GameSettings.T("Geniş", "Broad")
                   : GameSettings.T("Normal", "Regular"));

            var skinLbl = UiToolkitHost.UseDisplayFont(new Label(GameSettings.T("TEN RENGİ", "SKIN TONE")));
            skinLbl.AddToClassList("section-label");
            skinLbl.style.marginTop = 12;
            parent.Add(skinLbl);

            int activeTone = look.Style.SkinTone;
            var toneGrid = WrapGrid(parent);
            for (int i = 0; i < RiderLook.SkinTones.Length; i++)
            {
                int tone = i;
                var entry = RiderLook.SkinTones[i];
                bool chosen = activeTone == i;
                var tile = MakeWardrobeTile(toneGrid, ThreeAcross, 74, chosen, 850 + tone, () =>
                {
                    var next = look.Style;
                    next.SkinTone = tone;
                    look.SetStyle(next);
                    wardrobeFocus = 850 + tone;
                    suppressNextTransition = true;
                    BuildPage();
                }, ref initialFocus);

                var swatch = new VisualElement { pickingMode = PickingMode.Ignore };
                swatch.style.width = Length.Percent(100);
                swatch.style.height = 38;
                UiToolkitHost.SetRadius(swatch, 6);
                swatch.style.backgroundColor = entry.color;
                tile.Add(swatch);

                var lbl = new Label(GameSettings.T(entry.name, entry.en));
                lbl.style.fontSize = 15;
                lbl.style.color = chosen ? AlpinePalette.Orange : AlpinePalette.Snow;
                lbl.pickingMode = PickingMode.Ignore;
                tile.Add(lbl);
            }
        }

        // ---------- Skis / Snowboard ----------

        /// <summary>The kinds of ski, what the chosen one is like, and its marks.</summary>
        void BuildSkiKinds(VisualElement parent, RiderLook look, ref int initialFocus)
        {
            var chosen = look.Style.Skis;
            for (int line = 0; line < 2; line++)
            {
                var names = new string[3];
                for (int i = 0; i < 3; i++) names[i] = SkiKinds.Name((SkiKind)(line * 3 + i));
                int from = line * 3;
                WardrobeChoiceRow(parent, line == 0 ? GameSettings.T("Kayak tipi", "Ski type") : "", names, (int)chosen - from, 800 + from,
                    idx => { var n = look.Style; n.Skis = (SkiKind)(from + idx); look.SetStyle(n); }, ref initialFocus,
                    idx => (SkiKind)(from + idx) == chosen ? 1 : RiderLevel.ForSkis((SkiKind)(from + idx)));
            }

            var says = new Label(SkiKinds.Says(chosen));
            says.style.fontSize = 16;
            says.style.color = AlpinePalette.Ice;
            says.style.whiteSpace = WhiteSpace.Normal;
            says.style.marginBottom = 8;
            parent.Add(says);

            var marks = SkiKinds.Marks(chosen);
            var labels = new[] { GameSettings.T("Pist", "Piste"), GameSettings.T("Bol kar", "Powder"), GameSettings.T("Dönüş", "Turning"), GameSettings.T("Zıplama", "Jumping"), GameSettings.T("Tırmanış", "Climbing") };
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.marginBottom = 14;
            parent.Add(row);
            for (int i = 0; i < labels.Length; i++)
            {
                var cell = new VisualElement();
                cell.style.flexGrow = 1;
                cell.style.flexBasis = 0;
                if (i < labels.Length - 1) cell.style.marginRight = 10;
                row.Add(cell);
                var word = new Label(labels[i]);
                word.style.fontSize = 14;
                word.style.color = AlpinePalette.Snow;
                cell.Add(word);
                var track = new VisualElement();
                track.style.height = 6;
                track.style.marginTop = 4;
                track.style.backgroundColor = new Color(1f, 1f, 1f, 0.14f);
                track.style.overflow = Overflow.Hidden;
                UiToolkitHost.SetRadius(track, 3);
                cell.Add(track);
                var fill = new VisualElement();
                fill.style.height = Length.Percent(100);
                fill.style.width = Length.Percent(marks[i] * 20f);
                fill.style.backgroundColor = marks[i] >= 3.4f ? AlpinePalette.Success : marks[i] >= 2.4f ? AlpinePalette.Ice : AlpinePalette.Orange;
                track.Add(fill);
            }
        }

        void BuildGearRack(VisualElement parent, RiderLook look, bool board, ref int initialFocus)
        {
            int worn = board ? look.BoardDesign : look.SkiDesign;
            if (!board) BuildSkiKinds(parent, look, ref initialFocus);
            var grid = WrapGrid(parent);
            for (int i = 0; i < GearDesigns.All.Length; i++)
            {
                int index = i;
                var design = GearDesigns.All[i];
                bool owned = GearDesigns.Owns(i, board);
                bool active = worn == i;

                var tile = MakeWardrobeTile(grid, ThreeAcross, board ? 86 : 68, active, index,
                    () => Choose(index, owned, design.price, () => look.DressGear(index, board)),
                    ref initialFocus);

                var tex = GearDesigns.Sheet(i, board) ? GearDesigns.Sheet(i, board) : look.OwnSheet(board);
                var preview = new VisualElement { pickingMode = PickingMode.Ignore };
                preview.style.width = Length.Percent(100);
                preview.style.height = board ? 38 : 24;
                UiToolkitHost.SetRadius(preview, 6);
                preview.style.backgroundColor = new Color(0.06f, 0.09f, 0.14f, 0.85f);
                if (tex is Texture2D tex2d)
                {
                    preview.style.backgroundImage = new StyleBackground(tex2d);
                    preview.style.unityBackgroundScaleMode = ScaleMode.ScaleAndCrop;
                }
                tile.Add(preview);

                var meta = new VisualElement { pickingMode = PickingMode.Ignore };
                meta.style.flexDirection = FlexDirection.Row;
                meta.style.justifyContent = Justify.SpaceBetween;
                meta.style.width = Length.Percent(100);
                meta.style.paddingLeft = 4;
                meta.style.paddingRight = 4;
                tile.Add(meta);

                var nl = UiToolkitHost.UseBodyBold(new Label(SignTranslations.Localize(design.name)));
                nl.style.fontSize = 15;
                nl.style.color = AlpinePalette.Snow;
                meta.Add(nl);

                var tl = new Label(Tag(active, owned, design.price));
                if (!owned) Lock(tile, tl, RiderLevel.ForPrice(design.price));
                tl.style.fontSize = 14;
                tl.style.color = active ? AlpinePalette.Orange : AlpinePalette.Ice;
                meta.Add(tl);
            }
        }

        // ---------- Wardrobe UI Helpers ----------

        void WardrobeChoiceRow(VisualElement parent, string label, string[] options, int chosen, int focusBase, Action<int> onPick, ref int initialFocus, Func<int, int> opensAt = null)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.height = 48;
            row.style.marginBottom = 8;
            parent.Add(row);

            var lbl = new Label(label);
            lbl.style.width = 132;
            lbl.style.fontSize = 18;
            lbl.style.color = AlpinePalette.Ice;
            row.Add(lbl);

            var btnGroup = new VisualElement();
            btnGroup.style.flexDirection = FlexDirection.Row;
            btnGroup.style.flexGrow = 1;
            row.Add(btnGroup);

            for (int i = 0; i < options.Length; i++)
            {
                int idx = i;
                int fid = focusBase + i;
                bool active = i == chosen;
                var btn = new VisualElement();
                btn.AddToClassList("wardrobe-choice");
                if (active) btn.AddToClassList("wardrobe-choice--active");
                if (i == options.Length - 1) btn.style.marginRight = 0;

                var bl = UiToolkitHost.UseBodyBold(new Label(options[i]));
                bl.AddToClassList("wardrobe-choice__label");
                bl.pickingMode = PickingMode.Ignore;
                btn.Add(bl);
                int opens = opensAt?.Invoke(i) ?? 1;
                if (RiderLevel.Level < opens)
                {
                    btn.style.opacity = 0.5f;
                    bl.text = options[i] + GameSettings.T($" · sv {opens}", $" · lv {opens}");
                    bl.style.fontSize = 14;
                }

                Action click = () =>
                {
                    if (TooSoon(opens, fid)) return;
                    wardrobeFocus = fid;
                    onPick(idx);
                    UiAudio.Play(UiAudio.Cue.Click);
                    suppressNextTransition = true;
                    BuildPage();
                };
                btn.RegisterCallback<ClickEvent>(_ => click());
                int focusIdx = RegisterFocus(btn, "wardrobe-tile--focused", click);
                if (wardrobeFocus == fid) initialFocus = focusIdx;
                btnGroup.Add(btn);
            }
        }

        void WardrobeSliderRow(VisualElement parent, string label, float min, float max, float step, Func<float> get, Action<float> set, Func<float, string> format)
        {
            var row = new VisualElement();
            row.AddToClassList("setting-row");
            row.style.height = 50;
            row.style.paddingLeft = 12;
            row.style.paddingRight = 12;
            parent.Add(row);

            var lbl = new Label(label);
            lbl.style.width = 120;
            lbl.style.fontSize = 18;
            lbl.style.color = AlpinePalette.Ice;
            lbl.pickingMode = PickingMode.Ignore;
            row.Add(lbl);

            var hit = new VisualElement();
            hit.AddToClassList("slider-hit");
            row.Add(hit);

            var track = new VisualElement { pickingMode = PickingMode.Ignore };
            track.AddToClassList("slider-track");
            hit.Add(track);

            var fill = new VisualElement { pickingMode = PickingMode.Ignore };
            fill.AddToClassList("slider-fill");
            track.Add(fill);

            var thumb = new VisualElement { pickingMode = PickingMode.Ignore };
            thumb.AddToClassList("slider-thumb");
            track.Add(thumb);

            var readout = UiToolkitHost.UseDisplayFont(new Label(""));
            readout.style.width = 76;
            readout.style.fontSize = 20;
            readout.style.color = AlpinePalette.Snow;
            readout.style.unityTextAlign = TextAnchor.MiddleRight;
            readout.pickingMode = PickingMode.Ignore;
            row.Add(readout);

            void Refresh()
            {
                float v = Mathf.Clamp(get(), min, max);
                float pct = Mathf.InverseLerp(min, max, v) * 100f;
                fill.style.width = Length.Percent(pct);
                thumb.style.left = Length.Percent(pct);
                readout.text = format(v);
            }

            bool dragging = false;
            void SetFromX(float x)
            {
                float w = Mathf.Max(1f, hit.resolvedStyle.width);
                set(Mathf.Lerp(min, max, Mathf.Clamp01(x / w)));
                Refresh();
            }

            hit.RegisterCallback<PointerDownEvent>(e => { dragging = true; hit.CapturePointer(e.pointerId); SetFromX(e.localPosition.x); UiAudio.Play(UiAudio.Cue.Click); });
            hit.RegisterCallback<PointerMoveEvent>(e => { if (dragging) SetFromX(e.localPosition.x); });
            hit.RegisterCallback<PointerUpEvent>(e => { if (!dragging) return; dragging = false; if (hit.HasPointerCapture(e.pointerId)) hit.ReleasePointer(e.pointerId); });

            Refresh();
            RegisterFocus(row, "setting-row--focused", null, dir => { set(Mathf.Clamp(get() + dir * step, min, max)); Refresh(); });
        }

        VisualElement WardrobeSegmentBtn(VisualElement parent, string label, bool active, int fid, Action onClick, ref int initialFocus, bool isLast)
        {
            var btn = new VisualElement();
            btn.AddToClassList("wardrobe-choice");
            if (active) btn.AddToClassList("wardrobe-choice--active");
            if (isLast) btn.style.marginRight = 0;
            btn.style.height = 40;

            var lbl = UiToolkitHost.UseBodyBold(new Label(label));
            lbl.AddToClassList("wardrobe-choice__label");
            lbl.pickingMode = PickingMode.Ignore;
            btn.Add(lbl);

            btn.RegisterCallback<ClickEvent>(_ => { UiAudio.Play(UiAudio.Cue.Click); onClick(); });
            int idx = RegisterFocus(btn, "wardrobe-tile--focused", onClick);
            if (wardrobeFocus == fid) initialFocus = idx;
            parent.Add(btn);
            return btn;
        }

        // Widths that leave room for the 8 px after each tile on the page (620 less padding and border):
        // a pixel too many drops the last tile of every row, and the page grows over its own buttons.
        const float FourAcross = 132f, ThreeAcross = 178f;

        VisualElement WrapGrid(VisualElement parent)
        {
            var grid = new VisualElement();
            grid.style.flexDirection = FlexDirection.Row;
            grid.style.flexWrap = Wrap.Wrap;
            grid.style.justifyContent = Justify.FlexStart;
            parent.Add(grid);
            return grid;
        }

        VisualElement MakeWardrobeTile(VisualElement parent, float width, float height, bool selected, int fid, Action onClick, ref int initialFocus)
        {
            var tile = new VisualElement();
            tile.AddToClassList("wardrobe-tile");
            if (selected) tile.AddToClassList("wardrobe-tile--selected");
            tile.style.width = width;
            tile.style.height = height;
            tile.style.marginRight = 8;
            tile.style.marginBottom = 8;
            tile.RegisterCallback<ClickEvent>(_ => { UiAudio.Play(UiAudio.Cue.Click); onClick(); });
            int idx = RegisterFocus(tile, "wardrobe-tile--focused", onClick);
            if (wardrobeFocus == fid) initialFocus = idx;
            parent.Add(tile);
            return tile;
        }

        static void ColorSwatchBand(VisualElement parent, Color col, float pct)
        {
            var b = new VisualElement { pickingMode = PickingMode.Ignore };
            b.style.width = Length.Percent(pct);
            b.style.height = Length.Percent(100);
            b.style.backgroundColor = col;
            parent.Add(b);
        }

        /// <summary>Says so, and returns true, when something only opens at a higher level.</summary>
        bool TooSoon(int level, int focus)
        {
            if (RiderLevel.Level >= level) return false;
            wardrobeFocus = focus;
            wardrobeSays = GameSettings.T($"Seviye {level} olunca açılır", $"Opens at level {level}");
            suppressNextTransition = true;
            BuildPage();
            return true;
        }

        /// <summary>Dims a tile that has not opened yet, with the level it opens at in place of its price.</summary>
        static void Lock(VisualElement tile, Label tag, int level)
        {
            if (RiderLevel.Level >= level) return;
            tile.style.opacity = 0.5f;
            tag.text = GameSettings.T($"Seviye {level}", $"Level {level}");
        }

        static string Tag(bool worn, bool owned, int price) =>
            worn ? GameSettings.T("kullanımda", "in use") : owned ? GameSettings.T("senin", "owned")
            : price == 0 ? GameSettings.T("ücretsiz", "free") : UiKit.FormatNumber(price);

        void Choose(int index, bool owned, int price, Action take)
        {
            wardrobeFocus = index;
            if (!owned && TooSoon(RiderLevel.ForPrice(price), index)) return;
            if (!owned && Wallet.Coins < price)
                wardrobeSays = GameSettings.T("Paran yetmiyor", "Not enough coins");
            else
            {
                wardrobeSays = "";
                take();
            }
            suppressNextTransition = true;
            BuildPage();
        }
    }
}
