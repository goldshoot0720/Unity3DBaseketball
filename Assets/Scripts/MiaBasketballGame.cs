using UnityEngine;

namespace MiaCourt
{
    public enum MatchState { Home, Playing, Paused, Result }

    public sealed class MiaBasketballGame : MonoBehaviour
    {
        public MiaCourtAssets assets;
        public MatchState State { get; private set; } = MatchState.Home;
        public CatPlayer[] players;
        public Rigidbody ballBody;
        public TrailRenderer ballTrail;
        public Camera courtCamera;
        public CourtCamera cameraRig;
        public CourtAudio sound;
        public CourtHUD hud;
        public int selectedCharacter;
        public int selectedOpponent = 1;
        public bool pickingOpponent;
        public int OpponentIndex => selectedOpponent;
        public int holder = -1;
        public readonly int[] scores = new int[2];
        public readonly int[] attempts = new int[2];
        public readonly int[] baskets = new int[2];
        public float remaining = BasketballRules.MatchSeconds;
        public float shotClock = BasketballRules.PossessionSeconds;
        public float countdown;
        public float charge;
        public bool charging;
        public bool overtime;
        public string message = "";
        public float messageTime;
        public Color messageColor = Color.white;
        public float lastQuality;
        public int lastShotPoints;
        public int steals;
        public int blocks;
        /// <summary>Seconds left on the floating score popup over the hoop, and what it says.</summary>
        public float basketFlash;
        public int basketFlashPoints;
        public int basketFlashTeam;
        /// <summary>Easy, normal or hard: the shooting odds and how hard the computer plays.</summary>
        public CourtDifficulty difficulty = CourtDifficulty.Normal;
        public DifficultyTuning Tuning => DifficultyTuning.For(difficulty);
        public string DifficultyName => DifficultyTuning.LabelFor(difficulty);
        /// <summary>Home screen choice: a single match, or the eight-character knockout.</summary>
        public bool cupMode;
        /// <summary>The cup in progress, or null for a single match. Runtime only, never serialized.</summary>
        [System.NonSerialized] public CupBracket cup;
        public bool InCup => cup != null;
        public bool CupFinished => cup != null && cup.round == CupRound.Over;
        public string CupRoundName => cup != null ? cup.NextMatchName() : "";
        public bool IsBuzzerShot => buzzerShot;
        /// <summary>A match is over the moment either side gets there, whatever the clock says.</summary>
        public bool WinningScoreReached => scores[0] >= BasketballRules.WinningScore || scores[1] >= BasketballRules.WinningScore;
        public bool ShotInFlight => shotLive;
        public bool OpponentShotInFlight => shotLive && lastShooter == 1;
        public bool BetweenBaskets => scorePause > 0;
        public int HumanShotValue => BasketballRules.ShotValue(players[0].transform.position, BasketballRules.HoopFor(0));
        public int BestScore => PlayerPrefs.GetInt("MiaCourt.BestScore", 0);
        public bool StealInRange
        {
            get
            {
                if (players == null || State != MatchState.Playing || countdown > 0 || scorePause > 0)
                    return false;
                if (holder != 1 || pickupDelay > 0 || players[0].actionCooldown > 0 || players[1].Gathering) return false;
                return Vector3.Distance(players[0].transform.position, players[1].transform.position) < StealReach;
            }
        }

        float chargeAge;
        float chargeWindow = BasketballRules.LongShotWindow;
        float looseAge;
        float pickupDelay;
        float scorePause;
        float aiThink;
        float matchAge;
        int nextPossession;
        int lastShooter = -1;
        int shotPoints = 2;
        bool shotLive;
        bool buzzerShot;
        bool scoredThisFlight;
        Vector3 previousBall;
        Vector3 aiDirection;
        GameObject[] trajectory;
        /// <summary>Seconds this shot may be aimed, fixed when the meter opens so it never shrinks under the shooter.</summary>
        public float ChargeWindow => chargeWindow;
        public float ChargeSecondsRemaining => Mathf.Max(0, chargeWindow - chargeAge);
        /// <summary>Which way the meter is sweeping, so the bar can show the direction of travel.</summary>
        public bool ChargeRising => BasketballRules.SweepRising(chargeAge);
        /// <summary>How good a release would be right now, for colouring the meter.</summary>
        public float ChargeQuality => BasketballRules.ReleaseQuality(charge);
        // A swipe sweeps over a moment rather than testing a single frame, so a steal does not
        // demand frame-perfect timing, and whiffing costs far less than landing one.
        const float ReachSeconds = .30f;
        const float ReachRecovery = .35f;
        const float StealReach = 2.0f;

        void Start()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 0;
#else
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 1;
#endif
            Physics.gravity = Vector3.down * BasketballRules.Gravity;
            Time.fixedDeltaTime = 1f / 60f;
            CourtBuilder.Build(this);
            sound = gameObject.AddComponent<CourtAudio>();
            hud = gameObject.AddComponent<CourtHUD>();
            hud.game = this;
            difficulty = (CourtDifficulty)Mathf.Clamp(PlayerPrefs.GetInt("MiaCourt.Difficulty",(int)CourtDifficulty.Normal),
                (int)CourtDifficulty.Easy,(int)CourtDifficulty.Hard);
            CreatePlayers();
            CreateTrajectory();
            ShowHome();
        }

        void CreatePlayers()
        {
            players = new CatPlayer[2];
            for (int team = 0; team < 2; team++)
                players[team] = new GameObject(team == 0 ? "Human player" : "Computer player").AddComponent<CatPlayer>();
            ApplyCharacters();
        }

        void ApplyCharacters()
        {
            int cpu = OpponentIndex;
            BindPlayer(players[0], selectedCharacter, 0);
            BindPlayer(players[1], cpu, 1);
        }

        void BindPlayer(CatPlayer actor, int roster, int team)
        {
            actor.Initialize(assets.ModelFor(roster), assets.TextureFor(roster), team);
            actor.displayName = MiaCourtAssets.NameFor(roster);
        }

        public void SelectCharacter(int index)
        {
            if (!TryAssign(index, true)) return;
            ApplyCharacters();
            ShowHome();
            sound.Play(CourtSound.Select);
        }

        public void SelectOpponent(int index)
        {
            if (!TryAssign(index, false)) return;
            ApplyCharacters();
            ShowHome();
            sound.Play(CourtSound.Select);
        }

        public void SelectRosterSlot(int index)
        {
            // The cup draws its own opponents, so every pick there is a pick of you.
            if (pickingOpponent && !cupMode) SelectOpponent(index);
            else SelectCharacter(index);
        }

        public void SetDifficulty(CourtDifficulty level)
        {
            if (State != MatchState.Home || difficulty == level) return;
            difficulty = level;
            PlayerPrefs.SetInt("MiaCourt.Difficulty",(int)level);
            PlayerPrefs.Save();
            sound.Play(CourtSound.Select);
        }

        public void SetCupMode(bool on)
        {
            if (State != MatchState.Home || cupMode == on) return;
            cupMode = on;
            pickingOpponent = false;
            sound.Play(CourtSound.Select);
        }

        public void CycleSelection(int delta)
        {
            if (State != MatchState.Home || delta == 0) return;
            bool opponentPick = pickingOpponent && !cupMode;
            int blocked = opponentPick ? selectedCharacter : selectedOpponent;
            int current = opponentPick ? selectedOpponent : selectedCharacter;
            int next = current;
            int count = MiaCourtAssets.CharacterCount;
            for (int step = 0; step < count; step++)
            {
                next = (next + delta % count + count) % count;
                if (cupMode || next != blocked) break;
            }
            SelectRosterSlot(next);
        }

        bool TryAssign(int index, bool toPlayer)
        {
            if (State != MatchState.Home || index < 0 || index >= MiaCourtAssets.CharacterCount) return false;
            if (toPlayer)
            {
                if (index == selectedCharacter) return false;
                if (index == selectedOpponent)
                {
                    selectedOpponent = selectedCharacter;
                    selectedCharacter = index;
                    return true;
                }
                selectedCharacter = index;
                return true;
            }
            if (index == selectedOpponent) return false;
            if (index == selectedCharacter)
            {
                selectedCharacter = selectedOpponent;
                selectedOpponent = index;
                return true;
            }
            selectedOpponent = index;
            return true;
        }

        public void ShowHome()
        {
            Time.timeScale = 1;
            State = MatchState.Home;
            cup = null;
            charging = false;
            messageTime = 0;
            scorePause = 0;
            players[0].transform.position = new Vector3(1.5f,0,-.5f);
            players[1].transform.position = new Vector3(5.0f,0,1.0f);
            foreach (CatPlayer p in players) p.ResetMotion();
            GiveBall(0);
            cameraRig.SetView(1);
            cameraRig.Snap();
            SetTrajectory(false);
        }

        /// <summary>What the home screen's start button does: one match, or the first cup tie.</summary>
        public void StartSelected()
        {
            if (State != MatchState.Home) return;
            if (cupMode) StartCup();
            else { cup = null; StartMatch(); }
        }

        public void StartCup()
        {
            cup = new CupBracket();
            cup.Begin(selectedCharacter);
            StartCupMatch();
        }

        /// <summary>Walks out for whichever tie the bracket has the player in.</summary>
        void StartCupMatch()
        {
            CupTie tie = cup != null ? cup.PlayerTie() : null;
            if (tie == null) { ShowHome(); return; }
            string round = cup.NextMatchName();
            selectedOpponent = tie.Other(selectedCharacter);
            ApplyCharacters();
            StartMatch();
            ShowMessage(round + " · 對手 " + MiaCourtAssets.NameFor(selectedOpponent), CourtBuilder.Mint, 3.5f);
        }

        /// <summary>The result screen's primary button: next tie, a fresh cup, or a rematch.</summary>
        public void ContinueAfterResult()
        {
            if (State != MatchState.Result) return;
            if (cup == null) { StartMatch(); return; }
            if (cup.round == CupRound.Over) { StartCup(); return; }
            StartCupMatch();
        }

        public void StartMatch()
        {
            Time.timeScale = 1;
            State = MatchState.Playing;
            scores[0] = scores[1] = attempts[0] = attempts[1] = baskets[0] = baskets[1] = 0;
            remaining = BasketballRules.MatchSeconds;
            overtime = buzzerShot = false;
            steals = blocks = 0;
            basketFlash = 0;
            matchAge = 0;
            countdown = 3f;
            scorePause = 0;
            aiThink = 0;
            aiDirection = Vector3.zero;
            foreach (CatPlayer p in players) { p.ResetMotion(); p.distanceTravelled = 0; }
            ResetPossession(0);
            ShowMessage("往右側籃框進攻", CourtBuilder.Mint, 3.5f);
            sound.Play(CourtSound.Select);
        }

        public void TogglePause()
        {
            if (State == MatchState.Playing)
            {
                State = MatchState.Paused;
                Time.timeScale = 0;
                CancelCharge();
                hud.ResetTouch();
            }
            else if (State == MatchState.Paused)
            {
                State = MatchState.Playing;
                Time.timeScale = 1;
            }
        }

        public void GiveBall(int team)
        {
            foreach (CatPlayer player in players) player.Gathering = false;
            holder = team;
            if (!ballBody.isKinematic) { ballBody.linearVelocity = Vector3.zero; ballBody.angularVelocity = Vector3.zero; }
            ballBody.isKinematic = true;
            ballBody.detectCollisions = false;
            ballTrail.emitting = false;
            shotClock = BasketballRules.PossessionSeconds;
            shotLive = false;
            scoredThisFlight = false;
            lastShooter = -1;
            looseAge = 0;
            pickupDelay = .8f;
            charging = false;
            players[team].possessionAge = 0;
            SetTrajectory(false);
        }

        void ResetPossession(int team)
        {
            players[0].transform.position = new Vector3(-3.4f,0,-.5f);
            players[1].transform.position = new Vector3(3.4f,0,.5f);
            foreach (CatPlayer p in players) p.ResetMotion();
            GiveBall(team);
            hud.ResetTouch();
            scorePause = 0;
        }

        void Update()
        {
            if (players == null) return;
            if (Input.GetKeyDown(KeyCode.F11)) Screen.fullScreen = !Screen.fullScreen;
            if (Input.GetKeyDown(KeyCode.M)) sound.ToggleMute();
            if (State == MatchState.Home)
            {
                if (Input.GetKeyDown(KeyCode.C)) SetCupMode(!cupMode);
                if (Input.GetKeyDown(KeyCode.N))
                    SetDifficulty((CourtDifficulty)(((int)difficulty + 1) % 3));
                if (!cupMode && (Input.GetKeyDown(KeyCode.Tab) || Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.UpArrow) ||
                    Input.GetKeyDown(KeyCode.S) || Input.GetKeyDown(KeyCode.DownArrow)))
                    pickingOpponent = !pickingOpponent;
                if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A)) CycleSelection(-1);
                if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)) CycleSelection(1);
                for (int i = 0; i < MiaCourtAssets.CharacterCount && i < 9; i++)
                    if (Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1 + i)) ||
                        Input.GetKeyDown((KeyCode)((int)KeyCode.Keypad1 + i)))
                        SelectRosterSlot(i);
                if (MiaCourtAssets.CharacterCount > 9 &&
                    (Input.GetKeyDown(KeyCode.Alpha0) || Input.GetKeyDown(KeyCode.Keypad0)))
                    SelectRosterSlot(9);
                if (Input.GetKeyDown(KeyCode.Return)) StartSelected();
                foreach (CatPlayer p in players) p.Animate(Time.deltaTime, p.team == holder, true);
                UpdateHeldBall();
                UpdateMarkers();
                return;
            }
            if (Input.GetKeyDown(KeyCode.Escape) && (State == MatchState.Playing || State == MatchState.Paused))
            {
                TogglePause();
                return;
            }
            if (State == MatchState.Result)
            {
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.R)) ContinueAfterResult();
                return;
            }
            if (State != MatchState.Playing) return;
            float dt = Time.deltaTime;
            messageTime = Mathf.Max(0, messageTime - dt);
            basketFlash = Mathf.Max(0, basketFlash - dt);
            for (int i = 0; i < 3; i++)
                if (Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1 + i))) cameraRig.SetView(i);
            if (Input.GetKeyDown(KeyCode.V)) cameraRig.SetView((cameraRig.view + 1) % 3);
            if (countdown > 0)
            {
                countdown -= dt;
                foreach (CatPlayer p in players) p.Animate(dt,p.team == holder,false);
                UpdateHeldBall();
                UpdateMarkers();
                return;
            }
            if (scorePause > 0)
            {
                scorePause -= dt;
                if (scorePause <= 0)
                {
                    // The winning basket still gets its moment before the result screen takes over.
                    if (remaining <= 0 || WinningScoreReached) FinishMatch();
                    else ResetPossession(nextPossession);
                }
                return;
            }
            matchAge += dt;
            remaining = Mathf.Max(0,remaining-dt);
            pickupDelay = Mathf.Max(0,pickupDelay-dt);
            if (holder >= 0)
            {
                shotClock = Mathf.Max(0,shotClock-dt);
                if (shotClock <= 0)
                {
                    int team = 1-holder;
                    ResetPossession(team);
                    ShowMessage("進攻時間到 · 交換球權", Color.white, 2);
                }
            }
            if (remaining <= 0)
            {
                if (holder < 0 && shotLive && looseAge < 5 && ballBody.position.y > .5f) buzzerShot = true;
                else { FinishMatch(); return; }
            }
            if (!buzzerShot)
            {
                UpdateHuman(dt);
                UpdateAI(dt);
                SeparatePlayers();
                ResolveReach(dt);
            }
            foreach (CatPlayer p in players) p.Animate(dt,p.team == holder,false);
            UpdateMarkers();
            if (holder >= 0) UpdateHeldBall();
            else UpdateLooseBall(dt);
            if (charging) UpdateTrajectory();
        }

        void UpdateHuman(float dt)
        {
            float x = (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow) ? 1 : 0) -
                      (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow) ? 1 : 0);
            float z = (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow) ? 1 : 0) -
                      (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow) ? 1 : 0);
            hud.ReadTouch(out Vector2 stick, out bool touchDown, out bool touchHeld);
            Vector3 direction = new Vector3(x + stick.x, 0, z + stick.y);
            bool sprint = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) || stick.sqrMagnitude > .80f;
            players[0].Move(Vector3.ClampMagnitude(direction, 1) * (charging ? .28f : 1f), sprint, dt);
            bool mouse = !Application.isMobilePlatform && Input.touchCount == 0;
            bool actionDown = Input.GetKeyDown(KeyCode.Space) || touchDown ||
                (mouse && Input.GetMouseButtonDown(0) && !hud.PointerOverButton());
            if (holder == 0)
            {
                if (!charging && actionDown) BeginCharge();
                if (charging)
                {
                    AdvanceCharge(dt);
                    if (charging && !Input.GetKey(KeyCode.Space) && !touchHeld && !(mouse && Input.GetMouseButton(0)))
                        ReleaseShot(0,charge);
                }
            }
            else if (actionDown || Input.GetKeyDown(KeyCode.E)) TryDefense(0);
        }

        /// <summary>Opens the sweeping shot meter and locks in how long this spot is allowed to aim.</summary>
        public void BeginCharge()
        {
            if (charging || holder != 0 || State != MatchState.Playing || countdown > 0) return;
            charging = true;
            chargeAge = 0;
            charge = 0;
            chargeWindow = BasketballRules.ShotWindow(players[0].transform.position, BasketballRules.HoopFor(0));
            players[0].Gathering = true;
            players[0].FaceHoop();
        }

        public void CancelCharge()
        {
            charging = false;
            players[0].Gathering = false;
            SetTrajectory(false);
        }

        public void AdvanceCharge(float dt)
        {
            if (!charging || holder != 0 || State != MatchState.Playing || countdown > 0) return;
            chargeAge = Mathf.Min(chargeWindow, chargeAge + Mathf.Max(0, dt));
            charge = BasketballRules.SweepCharge(chargeAge);
            if (chargeAge >= chargeWindow)
            {
                ReleaseShot(0, charge);
                ShowMessage("拖太久 · 倉促出手", CourtBuilder.Coral, 1.5f);
            }
        }

        void UpdateAI(float dt)
        {
            CatPlayer ai = players[1];
            CatPlayer human = players[0];
            DifficultyTuning tuning = Tuning;
            aiThink -= dt;
            if (aiThink <= 0)
            {
                aiThink = tuning.thinkInterval;
                Vector3 destination;
                if (holder == 1)
                {
                    destination = new Vector3(-6.3f,0,Mathf.Sin(matchAge*.75f)*2.7f);
                    if (Vector3.Distance(ai.transform.position,human.transform.position) < 2.1f)
                        destination.z = human.transform.position.z > ai.transform.position.z ? -3.8f : 3.8f;
                    float range = Vector3.Distance(ai.transform.position,BasketballRules.HoopFor(1));
                    if (ai.possessionAge > tuning.patience && range < 7.8f)
                    {
                        ReleaseShot(1,Random.Range(tuning.aimLow,tuning.aimHigh));
                        aiDirection = Vector3.zero;
                        return;
                    }
                }
                else if (holder == 0)
                {
                    Vector3 towardHoop = BasketballRules.HoopFor(0)-human.transform.position;
                    towardHoop.y = 0;
                    destination = human.transform.position + towardHoop.normalized * (charging?1.05f:1.7f);
                    if (ai.actionCooldown <= 0 && pickupDelay <= 0 && Vector3.Distance(ai.transform.position,human.transform.position)<1.55f)
                    {
                        if (Random.value < tuning.stealChance) TryDefense(1);
                        else ai.actionCooldown = 1.4f;
                    }
                }
                else
                {
                    if (shotLive && lastShooter == 0 && Vector3.Distance(ai.transform.position + Vector3.up * 2, ballBody.position) < 2f)
                        TryDefense(1);
                    destination = ballBody.position + Vector3.ClampMagnitude(ballBody.linearVelocity*.15f,1.2f);
                    destination.y = 0;
                }
                Vector3 diff = destination-ai.transform.position;
                diff.y = 0;
                aiDirection = diff.magnitude < .20f ? Vector3.zero : diff.normalized;
            }
            ai.Move(aiDirection,false,dt*tuning.speed);
        }

        void SeparatePlayers()
        {
            Vector3 between = players[0].transform.position-players[1].transform.position;
            float distance = between.magnitude;
            if (distance >= 1.0f) return;
            Vector3 push = (distance < .01f ? Vector3.right : between/distance)*(1f-distance)*.5f;
            players[0].transform.position = BasketballRules.ClampToCourt(players[0].transform.position+push);
            players[1].transform.position = BasketballRules.ClampToCourt(players[1].transform.position-push);
        }

        /// <summary>Starts a swipe. Whether it connects is settled by ResolveReach while it stays live.</summary>
        public void TryDefense(int team)
        {
            CatPlayer actor = players[team];
            if (State != MatchState.Playing || countdown > 0 || scorePause > 0 || buzzerShot ||
                actor.actionCooldown > 0 || actor.reach > 0 || holder == team) return;
            if (holder < 0 && (!shotLive || lastShooter == team)) return;
            actor.reach = ReachSeconds;
            actor.actionCooldown = ReachSeconds + ReachRecovery;
            bool block = (holder < 0 && shotLive) || (holder == 1-team && players[1-team].Gathering);
            Vector3 target = holder >= 0 ? players[holder].transform.position : ballBody.position;
            actor.Defend(block, target);
        }

        void ResolveReach(float dt)
        {
            for (int team = 0; team < 2; team++)
            {
                CatPlayer actor = players[team];
                if (actor.reach <= 0) continue;
                actor.reach = Mathf.Max(0, actor.reach - dt);
                // Reaching the ball is the geometry; taking it is a roll against the difficulty.
                // The reach is spent on the first frame it connects either way, so one swipe is
                // one attempt and a whiff costs the recovery.
                if (!actor.IsBlocking && holder == 1-team && pickupDelay <= 0 &&
                    Vector3.Distance(actor.transform.position,players[1-team].transform.position) < StealReach)
                {
                    actor.reach = 0;
                    if (Random.value >= Tuning.StealOdds(team == 0))
                    {
                        if (team == 0) ShowMessage("抄截失手",Color.white,1.1f);
                        continue;
                    }
                    GiveBall(team);
                    if (team == 0) steals++;
                    ShowMessage(team == 0 ? "抄截成功！" : "球被搶走了，快回防！", team == 0 ? CourtBuilder.Mint : CourtBuilder.Coral,1.6f);
                    sound.Play(CourtSound.Steal);
                }
                else if (actor.IsBlocking && holder < 0 && shotLive && lastShooter != team &&
                    Vector3.Distance(actor.transform.position+Vector3.up*(2f+actor.jump),ballBody.position) < 1.6f)
                {
                    actor.reach = 0;
                    if (Random.value >= Tuning.BlockOdds(team == 0))
                    {
                        if (team == 0) ShowMessage("火鍋沒蓋到",Color.white,1.1f);
                        continue;
                    }
                    ballBody.linearVelocity = new Vector3(team==0?3.5f:-3.5f,5,Random.Range(-2f,2f));
                    shotLive = false;
                    if (team == 0) blocks++;
                    ShowMessage(team == 0 ? "火鍋！快搶籃板" : "被蓋火鍋了！",team == 0 ? CourtBuilder.Mint : CourtBuilder.Coral,1.6f);
                    sound.Play(CourtSound.Steal);
                }
            }
        }

        Vector3 ReleasePosition(CatPlayer actor)
        {
            Vector3 direction = BasketballRules.HoopFor(actor.team)-actor.transform.position;
            direction.y = 0;
            return actor.transform.position + Vector3.up*2.5f + direction.normalized*.50f;
        }

        public void ReleaseShot(int team, float releaseCharge)
        {
            if (holder != team || State != MatchState.Playing || countdown > 0) return;
            CatPlayer actor = players[team];
            Vector3 hoop = BasketballRules.HoopFor(team);
            Vector3 from = ReleasePosition(actor);
            float quality = BasketballRules.ReleaseQuality(releaseCharge);
            shotPoints = BasketballRules.ShotValue(actor.transform.position,hoop);
            // The difficulty sets the odds for a clean, unguarded release. A late release or a
            // hand in the face drags them down from there, which is what the meter is for.
            float odds = Tuning.Odds(team == 0,shotPoints) * Mathf.Lerp(.60f,1f,quality);
            Vector3 defender = players[1-team].transform.position-actor.transform.position;
            bool contested = defender.magnitude<1.7f &&
                Vector3.Dot(defender.normalized,(hoop-actor.transform.position).normalized)>.5f;
            if (contested) odds *= .62f;
            bool make = Random.value < Mathf.Clamp01(odds);
            // The outcome is settled here but still played out by the physics: a make is aimed
            // well inside the ring, a miss at the ring itself, so the ball rattles off real
            // geometry instead of being teleported through the net.
            float spread = make ? Random.Range(0f,.26f) : Random.Range(.46f,.88f);
            float phase = attempts[team]*2.39996f+team*.7f;
            Vector3 target = hoop + new Vector3(Mathf.Cos(phase)*spread,0,Mathf.Sin(phase)*spread);
            holder = -1;
            ballBody.isKinematic = false;
            ballBody.detectCollisions = true;
            ballBody.position = from;
            ballBody.linearVelocity = BasketballRules.LaunchVelocity(from,target,5.0f+Vector3.Distance(from,target)*.08f);
            ballBody.angularVelocity = new Vector3(0,0,team==0?-8f:8f);
            previousBall = from;
            ballTrail.Clear();
            ballTrail.emitting = true;
            shotLive = true;
            scoredThisFlight = false;
            lastShooter = team;
            looseAge = 0;
            pickupDelay = .75f;
            charging = false;
            attempts[team]++;
            actor.Shoot();
            SetTrajectory(false);
            sound.Play(CourtSound.Shot);
            if (team == 0)
            {
                lastQuality = quality;
                lastShotPoints = shotPoints;
                ShowMessage(quality >= .90f ? "完美出手！" : quality >= .67f ? "漂亮的出手" : releaseCharge<.68f ? "還沒到綠區" : "過了綠區",
                    quality>=.90f?CourtBuilder.Mint:Color.white,1.5f);
            }
        }

        void FixedUpdate()
        {
            if (State != MatchState.Playing || ballBody == null || holder >= 0 || scoredThisFlight) return;
            Vector3 current = ballBody.position;
            for (int team = 0; team < 2; team++)
            {
                if (BasketballRules.CrossedHoop(previousBall,current,BasketballRules.HoopFor(team)))
                {
                    RegisterBasket(team,lastShooter == team ? shotPoints : 2);
                    break;
                }
            }
            previousBall = current;
        }

        public void RegisterBasket(int team, int points)
        {
            if (scoredThisFlight || State != MatchState.Playing) return;
            scoredThisFlight = true;
            shotLive = false;
            scores[team] += points;
            baskets[team]++;
            nextPossession = 1-team;
            scorePause = 1.5f;
            basketFlash = 1.6f;
            basketFlashPoints = points;
            basketFlashTeam = team;
            charging = false;
            SetTrajectory(false);
            ShowMessage(players[team].displayName + (points == 3 ? " · 三分命中！" : " · 得分！"),team==0?CourtBuilder.Mint:CourtBuilder.Coral,2.3f);
            sound.Play(CourtSound.Score);
            if (scores[team] >= BasketballRules.WinningScore)
                ShowMessage(players[team].displayName + " 率先達到 " + BasketballRules.WinningScore + " 分！",
                    team == 0 ? CourtBuilder.Mint : CourtBuilder.Coral, 2.3f);
        }

        void UpdateLooseBall(float dt)
        {
            looseAge += dt;
            if (scorePause > 0 || buzzerShot) return;
            if (ballBody.position.y < 1.65f && pickupDelay <= 0)
            {
                int closest = -1;
                float best = 1.18f;
                for (int i = 0; i < 2; i++)
                {
                    Vector3 flat = ballBody.position; flat.y = 0;
                    float distance = Vector3.Distance(players[i].transform.position,flat);
                    if (distance < best) { best = distance; closest = i; }
                }
                if (closest >= 0)
                {
                    GiveBall(closest);
                    ShowMessage(closest==0?"拿到籃板，繼續進攻！":"對手拿到籃板",closest==0?CourtBuilder.Mint:CourtBuilder.Coral,1.3f);
                }
            }
            if (ballBody.position.y < -2 || Mathf.Abs(ballBody.position.x)>15 || Mathf.Abs(ballBody.position.z)>9 || looseAge > 9f)
            {
                ResetPossession(lastShooter >= 0 ? 1-lastShooter : 0);
                ShowMessage("重新發球",Color.white,1.3f);
            }
        }

        void UpdateHeldBall()
        {
            if (holder < 0) return;
            CatPlayer actor = players[holder];
            ballBody.position = actor.Dribble(Time.deltaTime, charging || (holder == 1 && actor.possessionAge > Tuning.gather));
            ballBody.transform.Rotate(75*Time.deltaTime,40*Time.deltaTime,10*Time.deltaTime,Space.World);
            if (actor.DribbleImpact && State == MatchState.Playing)
                sound.Play(CourtSound.Dribble,.32f);
        }

        void UpdateMarkers()
        {
            for (int i = 0; i < players.Length; i++)
            {
                players[i].selectionRing.SetActive(i == 0 || holder == i);
                var line = players[i].selectionRing.GetComponent<LineRenderer>();
                line.sharedMaterial.color = i == 0 ? CourtBuilder.Mint : CourtBuilder.Coral;
            }
        }

        void CreateTrajectory()
        {
            trajectory = new GameObject[22];
            Material mat = CourtBuilder.Material("Shot guide",new Color(.78f,1f,.85f));
            mat.EnableKeyword("_EMISSION"); mat.SetColor("_EmissionColor",new Color(.25f,.45f,.30f));
            for (int i = 0; i < trajectory.Length; i++)
            {
                trajectory[i] = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                trajectory[i].name = "Trajectory dot";
                var dotCollider = trajectory[i].GetComponent<Collider>();
                if (dotCollider != null) Destroy(dotCollider);
                trajectory[i].transform.localScale = Vector3.one*.085f;
                trajectory[i].GetComponent<Renderer>().sharedMaterial = mat;
                trajectory[i].GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                trajectory[i].SetActive(false);
            }
        }

        void SetTrajectory(bool visible)
        {
            if (trajectory == null) return;
            foreach (var dot in trajectory) dot.SetActive(visible);
        }

        void UpdateTrajectory()
        {
            SetTrajectory(true);
            Vector3 from = ReleasePosition(players[0]);
            Vector3 to = BasketballRules.HoopFor(0);
            Vector3 velocity = BasketballRules.LaunchVelocity(from,to,5+Vector3.Distance(from,to)*.08f);
            Vector3 flat = to-from; flat.y = 0;
            Vector3 planarVelocity = velocity; planarVelocity.y = 0;
            float duration = flat.magnitude/Mathf.Max(.1f,planarVelocity.magnitude);
            for (int i = 0; i < trajectory.Length; i++)
            {
                float t = duration*(i+1)/trajectory.Length;
                trajectory[i].transform.position = from+velocity*t+Physics.gravity*.5f*t*t;
            }
        }

        public void FinishMatch()
        {
            if (scores[0] == scores[1] && !WinningScoreReached)
            {
                overtime = true;
                buzzerShot = false;
                remaining = 30;
                countdown = 2;
                ResetPossession(scores[0]%2);
                ShowMessage("平手！加賽 30 秒",CourtBuilder.Mint,3);
                sound.Play(CourtSound.Buzzer);
                return;
            }
            State = MatchState.Result;
            Time.timeScale = 1;
            charging = false;
            SetTrajectory(false);
            if (!ballBody.isKinematic) { ballBody.linearVelocity = Vector3.zero; ballBody.angularVelocity = Vector3.zero; }
            ballBody.isKinematic = true;
            ballTrail.emitting = false;
            if (scores[0] > BestScore) { PlayerPrefs.SetInt("MiaCourt.BestScore",scores[0]); PlayerPrefs.Save(); }
            // The bracket only learns the result once the match is genuinely over, never on the
            // tie that sends it to overtime.
            if (cup != null && cup.round != CupRound.Over) cup.RecordPlayerResult(scores[0],scores[1]);
            sound.Play(CourtSound.Buzzer);
        }

        public void ShowMessage(string text, Color color, float seconds)
        {
            message = text; messageColor = color; messageTime = seconds;
        }

        void OnDestroy() { Time.timeScale = 1; }
    }
}
