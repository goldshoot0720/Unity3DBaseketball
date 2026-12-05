using System.Collections.Generic;
using UnityEngine;

namespace MiaCourt
{
    /// <summary>Match setup and courtside overlays, laid out inside the device's safe area.</summary>
    public sealed class CourtHUD : MonoBehaviour
    {
        public MiaBasketballGame game;
        readonly List<Rect> buttons = new List<Rect>();

        readonly Color paper = new Color32(248, 244, 228, 255);
        readonly Color muted = new Color32(187, 199, 186, 255);
        readonly Color ink = new Color32(19, 39, 38, 248);
        readonly Color inkDeep = new Color32(12, 29, 29, 252);
        readonly Color track = new Color32(56, 75, 70, 255);
        readonly Color wash = new Color32(220, 223, 208, 255);
        readonly Color darkText = new Color32(23, 46, 43, 255);
        readonly Color amber = new Color32(255, 193, 94, 255);
        readonly Color danger = new Color32(255, 120, 95, 255);
        Color Mint => CourtBuilder.Mint;
        Color Coral => CourtBuilder.Coral;

        GUIStyle label, button;
        Font fallbackFont;
        Texture2D ballMark;
        float scale = 1, width, height;
        Vector2 origin;
        bool compact, showControls;

        void Measure()
        {
            Rect safe = Screen.safeArea;
            if (safe.width <= 0 || safe.height <= 0) safe = new Rect(0, 0, Screen.width, Screen.height);
            compact = safe.width < safe.height * 1.15f;
            scale = Mathf.Max(.01f, Mathf.Min(safe.width / (compact ? 600f : 1180f), safe.height / (compact ? 860f : 720f)));
            origin = new Vector2(safe.x, Screen.height - safe.yMax);
            width = safe.width / scale;
            height = safe.height / scale;
        }

        Vector2 ToCanvas(Vector2 screen) => (new Vector2(screen.x, Screen.height - screen.y) - origin) / scale;

        public bool PointerOverButton()
        {
            Measure();
            Vector2 point = ToCanvas(Input.mousePosition);
            foreach (Rect rect in buttons) if (rect.Contains(point)) return true;
            return false;
        }

        void OnGUI()
        {
            if (game == null || game.players == null) return;
            if (label == null)
            {
                Font font = Resources.Load<Font>("NotoSansTC-Regular");
                if (font == null)
                {
                    fallbackFont = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft JhengHei", "PingFang TC", "Arial" }, 24);
                    font = fallbackFont;
                }
                label = new GUIStyle { font = font, clipping = TextClipping.Clip };
                button = new GUIStyle { font = font, fontSize = 18, alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Clip };
                ballMark = MakeBallMark();
            }
            touchSeen |= Input.touchCount > 0;
            Measure();
            Matrix4x4 previous = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(origin, Quaternion.identity, new Vector3(scale, scale, 1));
            buttons.Clear();
            if (game.State == MatchState.Home) Home();
            else if (game.State == MatchState.Result) Result();
            else
            {
                Scoreboard();
                if (game.State == MatchState.Paused) Pause();
                else Play();
            }
            GUI.matrix = previous;
        }

        void Home()
        {
            if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Tab)
                Event.current.Use();

            float pw = compact ? Mathf.Min(width - 40, 560) : 486;
            float px = compact ? (width - pw) / 2 : 28;
            float py = compact ? height - 682 : (height - 664) / 2;
            float x = px + 22, w = pw - 44;
            Fill(new Rect(px, py, pw, 664), paper);
            Fill(new Rect(px, py, pw, 100), inkDeep);
            Fill(new Rect(px, py, 6, 100), amber);
            Text(new Rect(x, py + 9, w, 27), "台北夕陽球場   /   一對一", 16, amber, FontStyle.Bold);
            Text(new Rect(x - 2, py + 33, w, 61), "喵喵街頭籃球", 44, paper, FontStyle.Bold);
            GUI.DrawTexture(new Rect(px + pw - 84, py + 19, 62, 62), ballMark);

            if (compact && showControls)
            {
                ControlsCard(px, py + 108, pw);
                if (Button(new Rect(x, py + 578, w, 58), "返回賽前設定", true, amber)) showControls = false;
                return;
            }

            PaperHeading(x, py + 112, w, "賽制", UseTouch ? "" : "C 切換");
            float half = (w - 6) / 2;
            if (Choice(new Rect(x, py + 142, half, 40), "單場比賽", !game.cupMode)) game.SetCupMode(false);
            if (Choice(new Rect(x + half + 6, py + 142, half, 40), "連續比賽", game.cupMode)) game.SetCupMode(true);
            Text(new Rect(x, py + 187, w, 23), game.cupMode ? "八人抽籤淘汰賽，最多出賽三場" : "從八位街頭球員中挑選你的對手", 15, darkText);

            PaperHeading(x, py + 218, w, "難度", UseTouch ? "" : "N 切換");
            float third = (w - 12) / 3;
            for (int i = 0; i < 3; i++)
            {
                var level = (CourtDifficulty)i;
                if (Choice(new Rect(x + i * (third + 6), py + 248, third, 40), DifficultyTuning.LabelFor(level), game.difficulty == level))
                    game.SetDifficulty(level);
            }
            DifficultyTuning odds = game.Tuning;
            float cell = w / 4;
            OddsCell(x, py + 299, cell, "空檔兩分", odds.playerTwo);
            OddsCell(x + cell, py + 299, cell, "空檔三分", odds.playerThree);
            OddsCell(x + cell * 2, py + 299, cell, "抄截", odds.playerSteal);
            OddsCell(x + cell * 3, py + 299, cell, "封蓋", odds.playerBlock);
            Fill(new Rect(x, py + 358, w, 1), wash);

            bool cpu = !game.cupMode && game.pickingOpponent;
            PaperHeading(x, py + 366, w, cpu ? "選擇對手" : "選擇球員", game.cupMode ? "其餘七位抽籤配對" : UseTouch ? "點選你或對手" : "Tab 切換選角位置");
            if (game.cupMode)
                Text(new Rect(x, py + 397, w, 38), "你   /   " + MiaCourtAssets.NameFor(game.selectedCharacter), 22, darkText, FontStyle.Bold);
            else
            {
                if (Choice(new Rect(x, py + 398, half, 39), "你  ·  " + MiaCourtAssets.NameFor(game.selectedCharacter), !cpu)) game.pickingOpponent = false;
                if (Choice(new Rect(x + half + 6, py + 398, half, 39), "對手  ·  " + MiaCourtAssets.NameFor(game.selectedOpponent), cpu)) game.pickingOpponent = true;
            }
            float bw = (w - 18) / 4;
            for (int i = 0; i < MiaCourtAssets.CharacterCount; i++)
            {
                bool you = i == game.selectedCharacter;
                bool rival = !game.cupMode && i == game.selectedOpponent;
                Rect rect = new Rect(x + (i % 4) * (bw + 6), py + 447 + (i / 4) * 46, bw, 40);
                if (PaintButton(rect, MiaCourtAssets.NameFor(i), you ? Mint : rival ? Coral : wash, darkText, 17, you || rival))
                    game.SelectRosterSlot(i);
            }

            if (Button(new Rect(x, py + 548, w, 58), game.cupMode ? "抽籤開賽" : "開始對決", true, amber))
            {
                showControls = false;
                game.StartSelected();
            }
            if (!UseTouch)
                Text(new Rect(x + w - 75, py + 548, 60, 58), "Enter", 15, darkText, FontStyle.Bold, TextAnchor.MiddleRight);
            Text(new Rect(x, py + 616, w, 30), "3 分 30 秒    /    搶 21 分    /    平手加賽 30 秒", 15, darkText, FontStyle.Normal, TextAnchor.MiddleCenter);

            if (!compact)
            {
                float sx = px + pw + 28, sw = width - sx - 28;
                if (showControls) ControlsCard(sx, height - 294, Mathf.Min(sw, 530));
                else Matchup(sx, height - 169, Mathf.Min(sw, 608));
            }
            HomeTools();
        }

        void PaperHeading(float x, float y, float w, string title, string key)
        {
            Text(new Rect(x, y, w / 2, 29), title, 20, darkText, FontStyle.Bold);
            Text(new Rect(x + w / 2, y, w / 2, 29), key, 14, darkText, FontStyle.Normal, TextAnchor.MiddleRight);
        }

        void OddsCell(float x, float y, float w, string title, float probability)
        {
            Text(new Rect(x, y, w, 22), title, 14, darkText);
            Text(new Rect(x, y + 18, w, 39), Mathf.RoundToInt(probability * 100) + "%", 25, darkText, FontStyle.Bold);
        }

        void Matchup(float x, float y, float w)
        {
            Fill(new Rect(x, y, w, 78), ink);
            Fill(new Rect(x, y, 5, 78), Mint);
            Fill(new Rect(x + w - 5, y, 5, 78), Coral);
            float side = w / 2 - 44;
            Text(new Rect(x + 20, y + 6, side, 24), "玩家", 14, Mint, FontStyle.Bold);
            Text(new Rect(x + 20, y + 28, side, 42), game.players[0].displayName, 28, paper, FontStyle.Bold);
            Text(new Rect(x + side, y + 12, 88, 54), "VS", 24, muted, FontStyle.Bold, TextAnchor.MiddleCenter);
            Text(new Rect(x + w - side - 20, y + 6, side, 24), game.cupMode ? "連續比賽" : "電腦", 14, Coral, FontStyle.Bold, TextAnchor.UpperRight);
            Text(new Rect(x + w - side - 20, y + 28, side, 42), game.cupMode ? "待抽籤" : game.players[1].displayName, 28, paper, FontStyle.Bold, TextAnchor.UpperRight);
        }

        void HomeTools()
        {
            float y = compact ? 20 : height - 70;
            float x = width - 410;
            if (Button(new Rect(x, y, 146, 44), showControls ? "收起操作說明" : "操作說明")) showControls = !showControls;
            if (Button(new Rect(x + 152, y, 108, 44), game.sound.Muted ? "音效 關" : "音效 開")) game.sound.ToggleMute();
            if (Button(new Rect(x + 266, y, 116, 44), Screen.fullScreen ? "視窗模式" : "全螢幕")) Screen.fullScreen = !Screen.fullScreen;
        }

        void ControlsCard(float x, float y, float w)
        {
            Fill(new Rect(x, y, w, 201), inkDeep);
            Text(new Rect(x + 18, y + 8, w - 36, 32), "操作說明", 22, amber, FontStyle.Bold);
            if (UseTouch)
            {
                KeyRow(x + 18, y + 48, "移動區", "拖曳左側移動區，推到邊緣衝刺");
                KeyRow(x + 18, y + 84, "投籃", "按住右側按鈕，指針進入綠區時放開");
                KeyRow(x + 18, y + 120, "防守", "貼身時抄截，對手出手時封蓋");
                KeyRow(x + 18, y + 156, "暫停", "點選右上角暫停比賽");
                return;
            }
            KeyRow(x + 18, y + 48, "WASD", "移動　·　按住 Shift 衝刺");
            KeyRow(x + 18, y + 84, "空白鍵", "按住瞄準，指針進入綠區時放開");
            KeyRow(x + 18, y + 120, "E", "貼身抄截，對手出手時跳起封蓋");
            KeyRow(x + 18, y + 156, "V / Esc", "切換視角／暫停比賽");
        }

        void KeyRow(float x, float y, string key, string meaning)
        {
            Fill(new Rect(x, y, 74, 30), track);
            Text(new Rect(x, y, 74, 30), key, 15, paper, FontStyle.Bold, TextAnchor.MiddleCenter);
            Text(new Rect(x + 88, y, 360, 30), meaning, 17, paper, FontStyle.Normal, TextAnchor.MiddleLeft);
        }

        void Scoreboard()
        {
            float x = compact ? 16 : 24, y = 18;
            const float sw = 346, labels = 238;
            Fill(new Rect(x, y, sw, 101), inkDeep);
            Fill(new Rect(x, y, sw, 24), track);
            string round = game.InCup ? game.CupRoundName : "單場比賽";
            Text(new Rect(x + 12, y, sw - 24, 24), round + "   /   " + game.DifficultyName + "   /   搶 " + BasketballRules.WinningScore + " 分", 14, paper, FontStyle.Bold, TextAnchor.MiddleLeft);
            for (int team = 0; team < 2; team++)
            {
                float row = y + 25 + team * 38;
                Color accent = team == 0 ? Mint : Coral;
                Fill(new Rect(x, row, 5, 37), accent);
                Text(new Rect(x + 13, row, 37, 37), team == 0 ? "你" : "電腦", 14, accent, FontStyle.Bold, TextAnchor.MiddleLeft);
                Text(new Rect(x + 53, row, 111, 37), game.players[team].displayName, 20, paper, FontStyle.Bold, TextAnchor.MiddleLeft);
                if (game.holder == team) Fill(new Rect(x + 168, row + 15, 7, 7), accent);
                Text(new Rect(x + 177, row - 2, 48, 40), game.scores[team].ToString(), 29, paper, FontStyle.Bold, TextAnchor.MiddleRight);
            }
            Fill(new Rect(x + 12, y + 63, labels - 24, 1), track);
            Fill(new Rect(x + labels, y + 25, 1, 76), track);
            int seconds = Mathf.CeilToInt(game.remaining);
            Color clock = seconds <= 10 ? danger : game.overtime ? amber : paper;
            Text(new Rect(x + labels, y + 30, sw - labels, 22), game.overtime ? "延長賽" : "比賽時間", 14, muted, FontStyle.Normal, TextAnchor.MiddleCenter);
            Text(new Rect(x + labels, y + 46, sw - labels, 48), (seconds / 60) + ":" + (seconds % 60).ToString("00"), 30, clock, FontStyle.Bold, TextAnchor.MiddleCenter);
            if (game.State == MatchState.Playing && Button(new Rect(width - 128, y, 104, 44), "暫停")) game.TogglePause();
        }

        void Play()
        {
            bool touch = UseTouch;
            if (!game.charging && !touch && game.countdown <= 0 && !game.BetweenBaskets)
            {
                float y = height - 86;
                float w = compact ? width - 52 : 534;
                Fill(new Rect(24, y, w, 62), ink);
                Fill(new Rect(24, y, 4, 62), SituationColour());
                Text(new Rect(40, y + 3, w - 32, 23), SituationLabel(), 14, SituationColour(), FontStyle.Bold);
                Text(new Rect(40, y + 25, w - 32, 33), PlayHint(), 17, paper);
            }
            StatusCard();
            if (game.countdown > 0)
            {
                int n = Mathf.CeilToInt(game.countdown);
                Text(new Rect((width - 230) / 2, height / 2 - 100, 230, 160), n.ToString(), 104, paper, FontStyle.Bold, TextAnchor.MiddleCenter);
            }
            if (game.messageTime > 0) Banner(game.message, game.messageColor, Mathf.Clamp01(game.messageTime / .25f));
            if (game.charging) ShotMeter();
            if (touch && game.countdown <= 0 && !game.BetweenBaskets) TouchPad();
            ScorePopup();
        }

        string SituationLabel()
        {
            if (game.IsBuzzerShot) return "壓哨球";
            if (game.holder == 0) return "進攻";
            if (game.holder == 1) return "防守";
            return game.ShotInFlight ? "投籃中" : "籃板球";
        }

        Color SituationColour() => game.holder == 0 ? Mint : game.holder == 1 ? Coral : amber;

        string PlayHint()
        {
            if (game.IsBuzzerShot) return "時間到，等待這次出手的結果";
            if (game.holder == 0)
                return (game.HumanShotValue == 3 ? "三分距離" : "兩分距離") + "   ·   按住空白鍵瞄準，綠區放開";
            if (game.holder == 1)
            {
                if (game.players[1].Gathering) return "對手準備出手，按 E 跳起封蓋";
                return game.StealInRange ? "已進入抄截範圍，按 E 出手" : "跟住持球者，貼身時按 E 抄截";
            }
            return game.OpponentShotInFlight ? "對手已出手，靠近籃球時按 E 封蓋" : "移動到落點，靠近籃球會自動撿起";
        }

        void StatusCard()
        {
            const float cw = 214;
            float x = width - cw - 24;
            float y = UseTouch || compact ? 75 : height - 112;
            Fill(new Rect(x, y, cw, 88), ink);
            bool held = game.holder >= 0 && !game.BetweenBaskets;
            float shot = game.shotClock;
            Color clock = held && shot <= 5f ? danger : amber;
            Text(new Rect(x + 14, y + 7, 110, 28), "進攻時間", 15, muted);
            Text(new Rect(x + 120, y + 2, 80, 34), held ? Mathf.CeilToInt(shot) + " 秒" : "—", 20, clock, FontStyle.Bold, TextAnchor.MiddleRight);
            Fill(new Rect(x + 14, y + 36, cw - 28, 4), track);
            if (held) Fill(new Rect(x + 14, y + 36, (cw - 28) * Mathf.Clamp01(shot / BasketballRules.PossessionSeconds), 4), clock);
            float stamina = game.players[0].stamina;
            Text(new Rect(x + 14, y + 45, 100, 27), "體力", 15, muted);
            Text(new Rect(x + 120, y + 44, 80, 28), Mathf.RoundToInt(stamina * 100) + "%", 17, paper, FontStyle.Bold, TextAnchor.MiddleRight);
            Fill(new Rect(x + 14, y + 74, cw - 28, 4), track);
            Fill(new Rect(x + 14, y + 74, (cw - 28) * stamina, 4), stamina < .2f ? danger : Mint);
        }

        void Banner(string text, Color colour, float alpha)
        {
            float bw = Mathf.Min(414, width - 44);
            float bx = (width - bw) / 2, by = compact ? 178 : 26;
            Color back = ink; back.a *= alpha;
            Fill(new Rect(bx, by, bw, 42), back);
            colour.a = alpha;
            Fill(new Rect(bx, by, 4, 42), colour);
            Text(new Rect(bx + 10, by, bw - 20, 42), text, 19, colour, FontStyle.Bold, TextAnchor.MiddleCenter);
        }

        public bool UseTouch => Application.isMobilePlatform || Input.touchCount > 0 || touchSeen;
        bool touchSeen;
        int moveFinger = -1, actionFinger = -1;
        Vector2 stick;
        Rect MovePad => new Rect(24, height - 172, 148, 148);
        Rect ActionPad => new Rect(width - 192, height - 133, 168, 109);

        // Track each finger from its own pad until release, even if it slides outside the pad.
        public void ReadTouch(out Vector2 movement, out bool actionDown, out bool actionHeld)
        {
            Measure();
            actionDown = actionHeld = false;
            bool moving = false;
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);
                touchSeen = true;
                Vector2 p = ToCanvas(touch.position);
                if (touch.phase == TouchPhase.Began)
                {
                    if (moveFinger < 0 && MovePad.Contains(p)) moveFinger = touch.fingerId;
                    else if (actionFinger < 0 && ActionPad.Contains(p))
                    {
                        actionFinger = touch.fingerId;
                        actionDown = true;
                    }
                }
                if (touch.phase == TouchPhase.Canceled && touch.fingerId == actionFinger) game.CancelCharge();
                if (touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled) continue;
                if (touch.fingerId == moveFinger)
                {
                    stick = Vector2.ClampMagnitude((p - MovePad.center) / 55f, 1);
                    moving = true;
                }
                if (touch.fingerId == actionFinger) actionHeld = true;
            }
            if (!moving) { moveFinger = -1; stick = Vector2.zero; }
            if (!actionHeld) actionFinger = -1;
            movement = new Vector2(stick.x, -stick.y);
        }

        public void ResetTouch()
        {
            moveFinger = actionFinger = -1;
            stick = Vector2.zero;
        }

        void TouchPad()
        {
            Rect pad = MovePad;
            Fill(pad, ink);
            Fill(new Rect(pad.center.x - 1, pad.y + 13, 2, pad.height - 26), track);
            Fill(new Rect(pad.x + 13, pad.center.y - 1, pad.width - 26, 2), track);
            Vector2 at = pad.center + stick * 47f;
            Fill(new Rect(at.x - 22, at.y - 18, 44, 36), Mint);
            Text(new Rect(at.x - 22, at.y - 18, 44, 36), stick.sqrMagnitude > .80f ? "衝刺" : "移動", 15, darkText, FontStyle.Bold, TextAnchor.MiddleCenter);
            bool canAct = game.holder >= 0 || game.OpponentShotInFlight;
            Fill(ActionPad, canAct ? (game.holder == 0 ? amber : Coral) : ink);
            string action = game.holder == 0 ? (game.charging ? "放開出手" : "按住投籃") :
                game.OpponentShotInFlight || game.players[1].Gathering ? "封蓋" : game.holder == 1 ? "抄截" : "等待籃板";
            Text(ActionPad, action, 24, canAct ? darkText : muted, FontStyle.Bold, TextAnchor.MiddleCenter);
        }

        /// <summary>
        /// The meter the shot hangs on. It shows the time left as a number and a draining bar,
        /// the good and perfect bands on the track, which way the needle is travelling, and
        /// says "放開" out loud while a release would land in the good band.
        /// </summary>
        void ShotMeter()
        {
            const float mw = 560, mh = 170;
            float mx = (width - mw) / 2, my = height - mh - (compact && UseTouch ? 188 : 24);
            Fill(new Rect(mx, my, mw, mh), inkDeep);

            bool longShot = game.HumanShotValue == 3;
            float left = game.ChargeSecondsRemaining;
            float window = Mathf.Max(.01f, game.ChargeWindow);
            Color timeColour = left < .5f ? danger : left < 1f ? amber : paper;

            Text(new Rect(mx + 24, my + 12, 300, 24), longShot ? "三分出手" : "兩分出手", 16,
                longShot ? amber : muted, FontStyle.Bold);
            Text(new Rect(mx + 24, my + 36, 240, 44), left.ToString("0.0") + " 秒", 34, timeColour, FontStyle.Bold);

            float quality = game.ChargeQuality;
            if (quality >= .90f)
                Text(new Rect(mx + mw - 304, my + 30, 280, 50), "完美！放開", 34, Mint, FontStyle.Bold, TextAnchor.MiddleRight);
            else if (quality >= .67f)
                Text(new Rect(mx + mw - 304, my + 30, 280, 50), "放開！", 34, Mint, FontStyle.Bold, TextAnchor.MiddleRight);
            else
                Text(new Rect(mx + mw - 304, my + 38, 280, 36), "等綠區…", 22, muted, FontStyle.Normal, TextAnchor.MiddleRight);

            // Time left, draining right to left.
            Fill(new Rect(mx + 24, my + 86, mw - 48, 4), track);
            Fill(new Rect(mx + 24, my + 86, (mw - 48) * Mathf.Clamp01(left / window), 4), timeColour);

            // The meter itself.
            float tx = mx + 24, ty = my + 104, tw = mw - 48, th = 34;
            Fill(new Rect(tx, ty, tw, th), track);
            float good = BasketballRules.GoodReleaseBand, perfect = BasketballRules.PerfectReleaseBand;
            float centre = BasketballRules.PerfectRelease;
            Color goodBand = Mint; goodBand.a = .35f;
            Fill(new Rect(tx + tw * (centre - good), ty, tw * good * 2, th), goodBand);
            Fill(new Rect(tx + tw * (centre - perfect), ty, tw * perfect * 2, th), Mint);

            // Needle, with a short fading tail on the side it came from.
            float nx = tx + tw * Mathf.Clamp01(game.charge);
            bool rising = game.ChargeRising;
            for (int i = 1; i <= 4; i++)
            {
                float offset = i * 7f * (rising ? -1 : 1);
                Color tail = Color.white; tail.a = .32f - i * .07f;
                Fill(new Rect(nx + offset - 2, ty + 4, 4, th - 8), tail);
            }
            Color needle = quality >= .90f ? Mint : quality >= .67f ? Color.white : new Color(1f, 1f, 1f, .85f);
            Fill(new Rect(nx - 3, ty - 8, 6, th + 16), needle);

            Text(new Rect(tx, ty + th + 2, 80, 20), "太早", 13, muted);
            Text(new Rect(tx + tw * centre - 40, ty + th + 2, 80, 20), "完美", 13, Mint, FontStyle.Bold, TextAnchor.UpperCenter);
            Text(new Rect(tx + tw - 80, ty + th + 2, 80, 20), "太晚", 13, muted, FontStyle.Normal, TextAnchor.UpperRight);
        }

        /// <summary>A "+2" or "+3" that rises off the hoop the ball went through, then fades.</summary>
        void ScorePopup()
        {
            if (game.basketFlash <= 0 || game.courtCamera == null) return;
            Vector3 hoop = BasketballRules.HoopFor(game.basketFlashTeam) + Vector3.up * .7f;
            Vector3 screen = game.courtCamera.WorldToScreenPoint(hoop);
            if (screen.z <= 0) return;
            float life = 1f - game.basketFlash / 1.6f;
            Vector2 point = ToCanvas(screen);
            float gx = Mathf.Clamp(point.x, 90, width - 90);
            float gy = Mathf.Clamp(point.y - life * 80f, 150, height - 150);
            Color colour = game.basketFlashTeam == 0 ? Mint : Coral;
            colour.a = Mathf.Clamp01(game.basketFlash / .5f);
            Color shadow = new Color(0, 0, 0, colour.a * .6f);
            string text = "+" + game.basketFlashPoints;
            int size = game.basketFlashPoints == 3 ? 64 : 54;
            Text(new Rect(gx - 98, gy - 48, 200, 90), text, size, shadow, FontStyle.Bold, TextAnchor.MiddleCenter);
            Text(new Rect(gx - 100, gy - 50, 200, 90), text, size, colour, FontStyle.Bold, TextAnchor.MiddleCenter);
        }

        // ------------------------------------------------------------------ pause

        void Pause()
        {
            Fill(new Rect(0, 0, width, height), new Color(0, 0, 0, .35f));
            const float pw = 450, ph = 396;
            float x = (width - pw) / 2, y = (height - ph) / 2;
            Fill(new Rect(x, y, pw, ph), inkDeep);
            Fill(new Rect(x, y, 6, 100), amber);
            Text(new Rect(x + 32, y + 20, pw - 64, 52), "比賽暫停", 34, paper, FontStyle.Bold);
            Text(new Rect(x + 32, y + 76, pw - 64, 24),
                (game.InCup ? game.CupRoundName : "單場比賽") + " · " + game.DifficultyName + " · " +
                game.scores[0] + " : " + game.scores[1], 16, muted);
            int previousSize = button.fontSize;
            button.fontSize = 21;
            if (Button(new Rect(x + 32, y + 120, pw - 64, 54), UseTouch ? "繼續比賽" : "繼續比賽    Esc", true)) game.TogglePause();
            button.fontSize = 18;
            if (Button(new Rect(x + 32, y + 186, pw - 64, 46), game.sound.Muted ? "音效：關    M" : "音效：開    M"))
                game.sound.ToggleMute();
            if (Button(new Rect(x + 32, y + 242, pw - 64, 46), game.InCup ? "放棄這次連續比賽，回主畫面" : "回到主畫面"))
                game.ShowHome();
            button.fontSize = previousSize;
            Text(new Rect(x + 32, y + 304, pw - 64, 80),
                UseTouch ? "左手移動，右手按住投籃、放開出手\n對手進攻時，右鍵可抄截或封蓋" : "空白鍵按住瞄準，綠區放開\nE 抄截／封蓋　·　V 切換視角\n三分線外 3 秒、線內 1.5 秒內出手", 15, muted);
        }

        // ------------------------------------------------------------------ result

        void Result()
        {
            if (game.InCup) { CupResult(); return; }
            Fill(new Rect(0, 0, width, height), new Color(0, 0, 0, .30f));
            const float pw = 548, ph = 412;
            float x = (width - pw) / 2, y = (height - ph) / 2;
            Fill(new Rect(x, y, pw, ph), paper);
            Fill(new Rect(x, y, pw, 166), inkDeep);
            bool won = game.scores[0] > game.scores[1];
            Color accent = won ? Mint : Coral;
            Fill(new Rect(x, y, 6, 166), accent);
            Text(new Rect(x + 28, y + 16, pw - 56, 24), "單場賽果   /   " + game.DifficultyName + (game.overtime ? "   /   加賽" : ""), 16, muted, FontStyle.Bold);
            Text(new Rect(x + 26, y + 43, pw - 52, 55), won ? "你贏了！" : "對手獲勝", 38, accent, FontStyle.Bold);
            Text(new Rect(x + 28, y + 116, pw - 56, 35), game.players[0].displayName + "   對   " + game.players[1].displayName, 20, paper);
            Text(new Rect(x + 266, y + 40, pw - 294, 72), game.scores[0] + " : " + game.scores[1], 48, paper, FontStyle.Bold, TextAnchor.MiddleRight);

            MatchStats(x + 28, y + 189, pw - 56);
            float bw = pw - 56;
            if (Button(new Rect(x + 28, y + 329, bw * .60f - 4, 54), UseTouch ? "再打一場" : "再打一場    Enter", true)) game.ContinueAfterResult();
            if (Button(new Rect(x + 32 + bw * .60f, y + 329, bw * .40f - 4, 54), "回到主畫面")) game.ShowHome();
        }

        /// <summary>Four numbers that say how the match went, plus the best score on record.</summary>
        void MatchStats(float x, float y, float w)
        {
            float cell = (w - 30) / 4;
            int made = game.baskets[0], tried = game.attempts[0];
            string rate = tried > 0 ? Mathf.RoundToInt(100f * made / tried) + "%" : "—";
            StatCell(new Rect(x, y, cell, 72), "命中", made + "/" + tried);
            StatCell(new Rect(x + (cell + 10), y, cell, 72), "命中率", rate);
            StatCell(new Rect(x + (cell + 10) * 2, y, cell, 72), "抄截", game.steals.ToString());
            StatCell(new Rect(x + (cell + 10) * 3, y, cell, 72), "火鍋", game.blocks.ToString());
            Text(new Rect(x, y + 84, w, 24), "單場最高紀錄   " + game.BestScore + " 分", 16, darkText);
        }

        void StatCell(Rect rect, string name, string value)
        {
            Fill(rect, wash);
            Text(new Rect(rect.x, rect.y + 4, rect.width, 24), name, 15, darkText, FontStyle.Normal, TextAnchor.UpperCenter);
            Text(new Rect(rect.x, rect.y + 28, rect.width, 38), value, 26, darkText, FontStyle.Bold, TextAnchor.UpperCenter);
        }

        // ------------------------------------------------------------------ cup

        void CupResult()
        {
            CupBracket cup = game.cup;
            Fill(new Rect(0, 0, width, height), new Color(0, 0, 0, .35f));
            float pw = compact ? Mathf.Min(600, width - 32) : 900;
            float ph = compact ? 662 : 610;
            float px = (width - pw) / 2, py = (height - ph) / 2;
            Fill(new Rect(px, py, pw, ph), inkDeep);
            bool over = cup.round == CupRound.Over;
            bool good = over ? cup.PlayerPlace <= 3 : cup.PlayerAdvanced;
            Fill(new Rect(px, py, pw, 6), good ? Mint : Coral);

            string headline = over
                ? (cup.PlayerPlace == 1 ? "冠軍！" : cup.PlayerPlace <= 3 ? CupBracket.PlaceName(cup.PlayerPlace) + "！" : CupBracket.PlaceName(cup.PlayerPlace))
                : cup.LastRoundName + (cup.PlayerAdvanced ? " · 晉級！" : " · 轉戰季軍賽");
            Text(new Rect(px + 32, py + 20, pw - 64, 50), headline, 36, good ? Mint : paper, FontStyle.Bold);
            if (cup.LastPlayerTie != null)
            {
                CupTie t = cup.LastPlayerTie;
                int mine = t.ScoreFor(cup.player), theirs = t.ScoreFor(t.Other(cup.player));
                Text(new Rect(px + 32, py + 70, pw - 64, 26),
                    "你 " + mine + " : " + theirs + " " + MiaCourtAssets.NameFor(t.Other(cup.player)) + "  ·  " + game.DifficultyName,
                    17, muted);
            }

            if (compact) DrawRoundList(px + 32, py + 108, pw - 64, cup);
            else DrawBracket(px + 32, py + 112, cup);

            float by = py + ph - 76, w = pw - 64;
            string next = over ? "重新抽籤" : cup.NextMatchName() + "  ·  對 " + MiaCourtAssets.NameFor(cup.PlayerTie().Other(cup.player));
            if (Button(new Rect(px + 32, by, w * .65f - 4, 52), next, true)) game.ContinueAfterResult();
            if (Button(new Rect(px + 36 + w * .65f, by, w * .35f - 4, 52), "回到主畫面")) game.ShowHome();
        }

        void DrawRoundList(float x, float y, float w, CupBracket cup)
        {
            foreach (CupTie tie in cup.quarters) { RoundRow(x, y, w, "八強", tie, cup.player); y += 48; }
            foreach (CupTie tie in cup.semis) { RoundRow(x, y, w, "四強", tie, cup.player); y += 48; }
            RoundRow(x, y, w, "冠軍賽", cup.final, cup.player);
            RoundRow(x, y + 48, w, "季軍賽", cup.bronze, cup.player);
            if (cup.round == CupRound.Over)
                Text(new Rect(x, y + 112, w, 32), "冠軍   " + MiaCourtAssets.NameFor(cup.champion) + "     亞軍   " +
                    MiaCourtAssets.NameFor(cup.runnerUp) + "     季軍   " + MiaCourtAssets.NameFor(cup.third), 16, amber);
        }

        void RoundRow(float x, float y, float w, string round, CupTie tie, int player)
        {
            Fill(new Rect(x, y, w, 42), track);
            Text(new Rect(x + 10, y, 64, 42), round, 15, muted, FontStyle.Bold, TextAnchor.MiddleLeft);
            if (tie == null)
            {
                Text(new Rect(x + 80, y, w - 100, 42), "等待前輪結果", 16, muted, FontStyle.Normal, TextAnchor.MiddleCenter);
                return;
            }
            float mid = x + w * .56f;
            Text(new Rect(x + 75, y, mid - x - 120, 42), MiaCourtAssets.NameFor(tie.left), 18, tie.left == player ? Mint : paper, FontStyle.Bold, TextAnchor.MiddleCenter);
            Text(new Rect(mid - 48, y, 96, 42), tie.played ? tie.leftScore + " : " + tie.rightScore : "對", 18, amber, FontStyle.Bold, TextAnchor.MiddleCenter);
            Text(new Rect(mid + 48, y, x + w - mid - 54, 42), MiaCourtAssets.NameFor(tie.right), 18, tie.right == player ? Mint : paper, FontStyle.Bold, TextAnchor.MiddleCenter);
        }

        /// <summary>
        /// The whole draw: eight names, then the four who went through, the two finalists and the
        /// champion, each centred on the pair it came from. The third-place match sits under it.
        /// </summary>
        void DrawBracket(float x, float y, CupBracket cup)
        {
            const float slotW = 186, slotH = 30, slotGap = 6, pairGap = 14, colGap = 26;
            float[] y0 = new float[8];
            for (int i = 0; i < 8; i++) y0[i] = y + 24 + i * (slotH + slotGap) + (i / 2) * pairGap;
            float[] y1 = new float[4];
            for (int j = 0; j < 4; j++) y1[j] = (y0[j * 2] + y0[j * 2 + 1]) / 2;
            float[] y2 = new float[2];
            for (int k = 0; k < 2; k++) y2[k] = (y1[k * 2] + y1[k * 2 + 1]) / 2;
            float y3 = (y2[0] + y2[1]) / 2;

            float c0 = x, c1 = x + slotW + colGap, c2 = c1 + slotW + colGap, c3 = c2 + slotW + colGap;
            Text(new Rect(c0, y, slotW, 20), "八強", 14, muted, FontStyle.Bold);
            Text(new Rect(c1, y, slotW, 20), "四強", 14, muted, FontStyle.Bold);
            Text(new Rect(c2, y, slotW, 20), "冠軍賽", 14, muted, FontStyle.Bold);
            Text(new Rect(c3, y, slotW, 20), "冠軍", 14, muted, FontStyle.Bold);

            // Quarter-finals.
            for (int i = 0; i < 8; i++)
            {
                CupTie tie = cup.quarters[i / 2];
                int who = i % 2 == 0 ? tie.left : tie.right;
                Slot(c0, y0[i], slotW, slotH, who, tie.played ? tie.ScoreFor(who) : -1, tie.played && tie.Winner == who, cup.player);
                Connector(c0 + slotW, y0[i] + slotH / 2, c1, y1[i / 2] + slotH / 2, tie.played && tie.Winner == who, who == cup.player);
            }
            // Semi-finals.
            for (int j = 0; j < 4; j++)
            {
                CupTie tie = cup.semis[j / 2];
                if (tie == null) { Slot(c1, y1[j], slotW, slotH, -1, -1, false, cup.player); continue; }
                int who = j % 2 == 0 ? tie.left : tie.right;
                Slot(c1, y1[j], slotW, slotH, who, tie.played ? tie.ScoreFor(who) : -1, tie.played && tie.Winner == who, cup.player);
                Connector(c1 + slotW, y1[j] + slotH / 2, c2, y2[j / 2] + slotH / 2, tie.played && tie.Winner == who, who == cup.player);
            }
            // Final.
            for (int k = 0; k < 2; k++)
            {
                if (cup.final == null) { Slot(c2, y2[k], slotW, slotH, -1, -1, false, cup.player); continue; }
                int who = k == 0 ? cup.final.left : cup.final.right;
                bool won = cup.final.played && cup.final.Winner == who;
                Slot(c2, y2[k], slotW, slotH, who, cup.final.played ? cup.final.ScoreFor(who) : -1, won, cup.player);
                Connector(c2 + slotW, y2[k] + slotH / 2, c3, y3 + slotH / 2, won, who == cup.player);
            }
            // Champion.
            Slot(c3, y3, slotW, slotH, cup.champion, -1, cup.champion >= 0, cup.player);
            if (cup.champion >= 0)
                Text(new Rect(c3, y3 + slotH + 6, slotW, 22), "亞軍 " + MiaCourtAssets.NameFor(cup.runnerUp), 14, muted);

            // Third-place match.
            float by = y0[7] + slotH + 22;
            Text(new Rect(c0, by, 120, 22), "季軍賽", 14, muted, FontStyle.Bold);
            if (cup.bronze == null)
                Text(new Rect(c0 + 80, by, 500, 22), "四強輸的兩位爭第三名", 14, muted);
            else
            {
                Slot(c0 + 80, by - 4, slotW, slotH, cup.bronze.left, cup.bronze.played ? cup.bronze.leftScore : -1,
                    cup.bronze.played && cup.bronze.Winner == cup.bronze.left, cup.player);
                Text(new Rect(c0 + 80 + slotW, by, 34, 22), "對", 14, muted, FontStyle.Normal, TextAnchor.UpperCenter);
                Slot(c0 + 114 + slotW, by - 4, slotW, slotH, cup.bronze.right, cup.bronze.played ? cup.bronze.rightScore : -1,
                    cup.bronze.played && cup.bronze.Winner == cup.bronze.right, cup.player);
            }
        }

        /// <summary>One name in the bracket. The player is always mint; winners are lit, losers dimmed.</summary>
        void Slot(float x, float y, float w, float h, int roster, int score, bool winner, int player)
        {
            bool you = roster >= 0 && roster == player;
            Fill(new Rect(x, y, w, h), winner ? new Color(.16f, .25f, .23f) : track);
            if (you) Fill(new Rect(x, y, 4, h), Mint);
            if (roster < 0)
            {
                Text(new Rect(x + 12, y + 3, w - 24, h - 4), "—", 15, muted);
                return;
            }
            string name = MiaCourtAssets.NameFor(roster) + (you ? "（你）" : "");
            Color face = you ? Mint : winner ? paper : muted;
            Text(new Rect(x + 12, y + 3, w - 56, h - 4), name, 15, face, winner || you ? FontStyle.Bold : FontStyle.Normal);
            if (score >= 0)
                Text(new Rect(x + w - 48, y + 3, 38, h - 4), score.ToString(), 15, face, FontStyle.Bold, TextAnchor.UpperRight);
        }

        /// <summary>An elbow line from one slot to the next round. Lit when that side went through.</summary>
        void Connector(float fromX, float fromY, float toX, float toY, bool advanced, bool player)
        {
            Color line = advanced ? (player ? Mint : new Color(.55f, .62f, .58f)) : new Color(.24f, .31f, .29f);
            float midX = (fromX + toX) / 2;
            Fill(new Rect(fromX, fromY - 1, midX - fromX, 2), line);
            Fill(new Rect(midX - 1, Mathf.Min(fromY, toY) - 1, 2, Mathf.Abs(toY - fromY) + 2), line);
            Fill(new Rect(midX, toY - 1, toX - midX, 2), line);
        }

        // ------------------------------------------------------------------ shared pieces

        bool Choice(Rect rect, string text, bool selected) =>
            PaintButton(rect, text, selected ? darkText : wash, selected ? paper : darkText, 18, selected);

        bool Button(Rect rect, string text, bool primary = false, Color accent = default) =>
            PaintButton(rect, text, primary ? (accent.a > 0 ? accent : amber) : track,
                primary ? darkText : paper, primary ? 22 : button.fontSize, primary);

        bool PaintButton(Rect rect, string text, Color background, Color foreground, int size, bool bold)
        {
            buttons.Add(rect);
            bool hover = rect.Contains(Event.current.mousePosition);
            Fill(rect, hover ? Color.Lerp(background, foreground, .13f) : background);
            int oldSize = button.fontSize;
            button.fontSize = size;
            button.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            button.normal.textColor = button.hover.textColor = button.active.textColor = button.focused.textColor = foreground;
            bool clicked = GUI.Button(rect, text, button);
            button.fontSize = oldSize;
            return clicked;
        }

        void Text(Rect rect, string text, int size, Color color, FontStyle weight = FontStyle.Normal, TextAnchor alignment = TextAnchor.UpperLeft)
        {
            label.fontSize = size;
            label.fontStyle = weight;
            label.alignment = alignment;
            label.normal.textColor = color;
            GUI.Label(rect, text, label);
        }

        static void Fill(Rect rect, Color color)
        {
            Color before = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = before;
        }

        Texture2D MakeBallMark()
        {
            const int size = 128;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                Vector2 p = new Vector2(x + .5f - size / 2, y + .5f - size / 2) / 60f;
                // Rotate the four seams together inside the circular outline.
                Vector2 uv = new Vector2(.8f * p.x + .6f * p.y, -.6f * p.x + .8f * p.y);
                float curve = .51f + .46f * uv.y * uv.y;
                float seam = Mathf.Min(Mathf.Min(Mathf.Abs(uv.x), Mathf.Abs(uv.y)), Mathf.Abs(Mathf.Abs(uv.x) - curve));
                Color color = Color.Lerp(inkDeep, amber, Mathf.Clamp01((seam - .028f) * 60));
                color.a = Mathf.Clamp01((1 - p.magnitude) * 60);
                pixels[y * size + x] = color;
            }
            var mark = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            mark.SetPixels32(pixels);
            mark.Apply(false, true);
            return mark;
        }

        void OnDestroy()
        {
            if (ballMark != null) Destroy(ballMark);
            if (fallbackFont != null) Destroy(fallbackFont);
        }
    }
}
