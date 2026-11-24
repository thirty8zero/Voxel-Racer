using UnityEngine;

namespace VoxelRacer
{
    /// <summary>Tracks mission score and presents the top-centre progress HUD.</summary>
    public sealed partial class VoxelMissionProgress : MonoBehaviour
    {
        public static VoxelMissionProgress Active { get; private set; }

        public VoxelMissionTuning Tuning { get; private set; }
        public string DisplayName => VoxelTrackDefinition.ResolveDisplayName(VoxelRacerBootstrap.ActiveTrack, Tuning);
        public int Points { get; private set; }
        public VoxelMissionBreakdown Breakdown { get; } = new();
        public float Percent
        {
            get
            {
                if (IsComplete) return 1f;
                float progress;
                if (IsBossEncounter)
                    progress = missionBoss != null ? 1f - missionBoss.HealthPercent : 0f;
                else
                    progress = Tuning == null ? 0f : (float)Points / Tuning.requiredPoints;
                // Keep incomplete missions short of a full bar, even if score or
                // boss-health math would otherwise round/clamp all the way to 1.
                return Mathf.Clamp(progress, 0f, .999f);
            }
        }
        public bool IsComplete { get; private set; }
        /// <summary>The enemy whose player-awarded score completed this mission; its shell keeps its normal lifetime.</summary>
        public Component CompletionEnemy { get; private set; }
        public bool IsFailed {get;private set;}
        public void FailBossEncounter() { if(IsBossEncounter && !IsComplete) { IsFailed=true; ResetKillChain(); } }
        public bool IsBossEncounter {get;private set;}
        private VoxelEnemyCar missionBoss;
        public VoxelEnemyCar BossVehicle => missionBoss;
        private string bossName;
        public void SetBossEncounter(bool enabled) {IsBossEncounter=enabled;missionBoss=null;radarDestroyedAt=-1f;bossArrivedAt=-1f;radarStatusElapsed=0f;radarCoordinatesVisible=false;}
        public void ShowBoss(VoxelEnemyCar boss,string name) {missionBoss=boss;bossName=name;bossArrivedAt=Time.unscaledTime;HideRadarCoordinates();}
        private float radarDestroyedAt = -1f, bossArrivedAt = -1f;
        private float radarStatusElapsed;
        private bool radarCoordinatesVisible;
        public void ShowRadarDestroyed()
        {
            if (radarDestroyedAt >= 0f) return;
            radarDestroyedAt = Time.unscaledTime;
            radarStatusElapsed = 0f;
            radarCoordinatesVisible = true;
        }
        public void HideRadarCoordinates() => radarCoordinatesVisible = false;
        public void CompleteBossEncounter()
        {
            if(IsBossEncounter && !IsComplete && !IsFailed && missionBoss!=null && missionBoss.CurrentHealth<=0)
            {
                CompletionEnemy = missionBoss;
                CompleteMission();
            }
        }
        public float RemainingTime { get; private set; }
        public bool TimeBonusAvailable => RemainingTime > 0f;
        public Vector2 PercentageScreenPosition { get; private set; }
        public Vector2 ScoreScreenPosition { get; private set; }
        public int BaseCurrencyEarned { get; private set; }
        public int TimeBonusCurrencyEarned { get; private set; }
        public int RemainingTimeBonusSeconds { get; private set; }
        public float RemainingTimeMultiplierBonus { get; private set; }
        public int TotalCurrencyEarned { get; private set; }
        public int BonusCashEarned { get; private set; }
        public void AddBonusCash(int amount)
        {
            if (Tuning != null && !IsComplete && !IsFailed && amount > 0) BonusCashEarned += amount;
        }
        public float DestructionMultiplierBonus { get; private set; }
        public float EffectiveTimeBonusMultiplier { get; private set; } = 1f;
        public float FinalRewardMultiplier => Mathf.Round((EffectiveTimeBonusMultiplier + RemainingTimeMultiplierBonus) * 1000f) / 1000f;
        private readonly System.Collections.Generic.List<MultiplierFlight> multiplierFlights = new();
        private struct MultiplierFlight { public float amount, startedAt, valueAfter; public string reason; public Vector2 origin; }
        private float displayedMultiplierBonus, multiplierPulseUntil;
        private const float MultiplierTravelDuration = .68f;
        private static bool IsVoxelMultiplier(string reason) => reason == "VOXEL DAMAGE" ||
            reason == "CIVILIAN DAMAGE" || reason == "ENEMY VOXELS";
        private float GetMultiplierHoldDuration(string reason)
        {
            if (Tuning == null) return .17f;
            float hold = IsVoxelMultiplier(reason) ? Tuning.voxelMultiplierPopupHoldSeconds :
                reason == "ENEMY DESTROYED" || reason == "CIVILIAN DESTROYED"
                    ? Tuning.destroyedVehicleMultiplierPopupHoldSeconds : Tuning.multiplierPopupHoldSeconds;
            return Mathf.Max(0f, hold);
        }
        private float pendingVoxelChange, lastVoxelDamageAt;
        private Vector2 pendingVoxelOrigin;
        private int enemyVoxelsTowardsReward;
        private const int EnemyVoxelsPerReward = 10;
        private double overtimeSeconds;
        private const float MultiplierDecayPerSecond = .1f;
        private const float CompletionMultiplierPerSecond = .01f;

        private void FlushVoxelPopup()
        {
            if (Mathf.Abs(pendingVoxelChange) < .0001f || Time.unscaledTime - lastVoxelDamageAt <
                Mathf.Max(0f, Tuning != null ? Tuning.civilianVoxelPopupQuietSeconds : 1f)) return;
            multiplierFlights.Add(new MultiplierFlight { amount = pendingVoxelChange, startedAt = Time.unscaledTime,
                valueAfter = EffectiveTimeBonusMultiplier, reason = "VOXEL DAMAGE", origin = pendingVoxelOrigin });
            pendingVoxelChange = 0;
        }

        public void AddMultiplierBonus(float amount)
        {
            if (amount > 0) ChangeMultiplier(amount, "BOX PRIZE");
        }

        public void ChangeMultiplier(float amount, string reason, Vector3? worldPosition = null)
        {
            if (Tuning == null || IsComplete || IsFailed || amount == 0 ||
                (startCountdown != null && !startCountdown.IsComplete)) return;
            float before = EffectiveTimeBonusMultiplier;
            EffectiveTimeBonusMultiplier = Mathf.Round(Mathf.Clamp(before + amount, 1f,
                Mathf.Max(1f, Tuning.maximumTimeMultiplier)) * 1000f) / 1000f;
            float delta = EffectiveTimeBonusMultiplier - before;
            DestructionMultiplierBonus = EffectiveTimeBonusMultiplier - StartingMultiplier;
            if (Mathf.Abs(delta) < .0001f) return;
            Breakdown.Add(delta > 0 ? VoxelMissionBreakdown.Group.MultiplierGained : VoxelMissionBreakdown.Group.MultiplierLost,
                reason, Mathf.Abs(delta));
            var origin = new Vector2(.5f, .45f);
            if (worldPosition.HasValue && Camera.main != null)
            {
                var screen = Camera.main.WorldToViewportPoint(worldPosition.Value);
                if (screen.z > 0) origin = new Vector2(Mathf.Clamp(screen.x, .15f, .85f), Mathf.Clamp(1f-screen.y, .3f, .8f));
            }
            if (reason == "CIVILIAN DAMAGE")
            {
                pendingVoxelChange += delta;
                lastVoxelDamageAt = Time.unscaledTime;
                pendingVoxelOrigin = origin;
                return;
            }
            int last = multiplierFlights.Count - 1;
            if (reason != "KILL CHAIN COMBO" && last >= 0 && multiplierFlights[last].reason == reason &&
                Time.unscaledTime - multiplierFlights[last].startedAt < .15f)
            {
                var grouped = multiplierFlights[last]; grouped.amount += delta;
                grouped.valueAfter = EffectiveTimeBonusMultiplier; multiplierFlights[last] = grouped;
            }
            else multiplierFlights.Add(new MultiplierFlight { amount = delta, reason = reason,
                startedAt = Time.unscaledTime, valueAfter = EffectiveTimeBonusMultiplier, origin = origin });
        }

        public static void ReportEnemyVoxelDestroyed(int count, Vector3 position)
        {
            var mission = Active;
            if (count <= 0 || mission?.Tuning == null || mission.IsComplete || mission.IsFailed ||
                (mission.startCountdown != null && !mission.startCountdown.IsComplete)) return;
            // Carry partial groups across hits and enemies, but never across missions.
            long total = (long)mission.enemyVoxelsTowardsReward + count;
            int rewards = (int)(total / EnemyVoxelsPerReward);
            mission.enemyVoxelsTowardsReward = (int)(total % EnemyVoxelsPerReward);
            if (rewards > 0)
                mission.ChangeMultiplier(mission.Tuning.enemyVoxelMultiplier * rewards, "ENEMY VOXELS", position);
        }
        public static void ReportCivilianVoxelDestroyed(int count, Vector3 position)
        {
            if (count > 0 && Active?.Tuning != null)
                Active.ChangeMultiplier(-Active.Tuning.civilianVoxelMultiplierPenalty * count, "CIVILIAN DAMAGE", position);
        }

        private VoxelStartCountdown startCountdown;
        private bool rewardAwarded;
        private Font percentageSymbolFont;
        private const float ScorePenaltyFlashSeconds = .5f;
        private const float ScorePenaltyFlashHoldSeconds = .15f;
        private float lastScorePenaltyAt = float.NegativeInfinity;

        private Color GetMissionScoreColour(Color normal)
        {
            float age = Time.unscaledTime - lastScorePenaltyAt;
            return Color.Lerp(new Color(1f, .15f, .1f), normal,
                Mathf.Clamp01((age - ScorePenaltyFlashHoldSeconds) /
                    (ScorePenaltyFlashSeconds - ScorePenaltyFlashHoldSeconds)));
        }

        public void Configure(VoxelMissionTuning tuning)
        {
            CancelCompletionSlowMotion();
            Tuning = tuning;
            IsBossEncounter=false;missionBoss=null;
            radarDestroyedAt = bossArrivedAt = -1f;
            radarStatusElapsed = 0f;
            radarCoordinatesVisible = false;
            Breakdown.Clear();
            Points = 0;
            lastScorePenaltyAt = float.NegativeInfinity;
            BonusCashEarned = 0;
            DestructionMultiplierBonus = 0;
            EffectiveTimeBonusMultiplier = StartingMultiplier;
            displayedMultiplierBonus = EffectiveTimeBonusMultiplier;
            multiplierPulseUntil = 0;
            multiplierFlights.Clear();
            ResetKillChain();
            enemyVoxelsTowardsReward = 0;
            pendingVoxelChange = 0;
            PercentageScreenPosition = new Vector2(Screen.width * .5f, 39f);
            ScoreScreenPosition = new Vector2(Screen.width * .5f, 39f);
            IsComplete = false; IsFailed = false;
            CompletionEnemy = null;
            timeExtensionStartedAt = float.NegativeInfinity;
            timeExtensionAmount = 0;
            RemainingTime = tuning != null ? tuning.timeLimitSeconds : 0f;
            overtimeSeconds = 0;
            RemainingTimeBonusSeconds = 0;
            RemainingTimeMultiplierBonus = 0;
            rewardAwarded = false;
            BaseCurrencyEarned = 0;
            TimeBonusCurrencyEarned = 0;
            TotalCurrencyEarned = 0;
        }

        public void SetStartCountdown(VoxelStartCountdown countdown) => startCountdown = countdown;

        private void OnEnable() => Active = this;

        private void OnDisable()
        {
            CancelCompletionSlowMotion();
            if (Active == this)
                Active = null;
        }

        public static void ReportEnemyVoxelDamage(int count = 1, Component vehicle = null)
        {
            if (count > 0 && Active != null) Active.lastVoxelDamageAt = Time.unscaledTime;
            if (Active?.Tuning != null)
                Active.AddEnemyPoints(Active.Tuning.enemyVoxelDamagePoints * count, "Enemy weapon damage", vehicle, count);
        }

        /// <summary>Returns the score currently awarded by one successful enemy weapon hit.</summary>
        public static int GetEnemyVoxelDamagePoints(int count = 1) =>
            Active?.Tuning != null ? Active.Tuning.enemyVoxelDamagePoints * count : 0;

        /// <summary>Award ram score directly from the enemy's configured ram-damage amount, rather than its visual voxel debris count.</summary>
        public static void ReportEnemyRamDamage(float damage, Component vehicle = null)
        {
            if (Active?.Tuning != null && damage > 0f)
                Active.AddEnemyPoints(Mathf.RoundToInt(damage), "Enemy ram / wheel-spike damage", vehicle);
        }

        /// <summary>Ram score is intentionally tied to the enemy's configured player-ram damage.</summary>
        public static int GetEnemyRamDamagePoints(float damage) =>
            Active?.Tuning != null && damage > 0f ? Mathf.RoundToInt(damage) : 0;

        public static void ReportEnemyVehicleDestroyed(Vector3? position = null, VoxelEnemyVehicleTuning enemy = null, Component vehicle = null)
        {
            if (Active?.Tuning != null)
            {
                Active.ChangeMultiplier(Active.Tuning.enemyDestroyedMultiplier, "ENEMY DESTROYED", position);
                Active.RegisterKillChainEnemy(position);
                string source = enemy != null ? enemy.displayName + " destroyed" : "Enemy vehicles destroyed";
                Active.AddEnemyPoints(GetEnemyVehicleDestroyedPoints(enemy), source, vehicle);
            }
        }

        public static int GetEnemyVehicleDestroyedPoints(VoxelEnemyVehicleTuning enemy = null) =>
            Active?.Tuning != null ? Mathf.Max(0, enemy != null ? enemy.destructionScore : Active.Tuning.enemyVehicleDestroyedPoints) : 0;

        public static void ReportFuelDrumDestroyed(int drumCount = 1, Vector3? position = null)
        {
            if (Active?.Tuning != null)
            {
                Active.ChangeMultiplier(Active.Tuning.barrelMultiplier * Mathf.Max(0, drumCount), "BARRELS DESTROYED", position);
                Active.AddPoints(Active.Tuning.fuelDrumDestroyedPoints, "Fuel-drum groups destroyed");
            }
        }

        public static int GetFuelDrumDestroyedPoints() =>
            Active?.Tuning != null ? Active.Tuning.fuelDrumDestroyedPoints : 0;

        public static void ReportCivilianNearMiss(int points, Vector3? position = null)
        {
            if (Active?.Tuning != null && points > 0)
            {
                Active.ChangeMultiplier(Active.Tuning.nearMissMultiplier, "CLOSE CALL", position);
                Active.AddPoints(points, "Civilian near misses");
            }
        }

        public static void ReportCivilianVoxelDamage(int count = 1)
        {
            var mission = Active;
            if (count > 0 && Active != null) Active.lastVoxelDamageAt = Time.unscaledTime;
            if (mission?.Tuning != null && !mission.IsComplete && !mission.IsFailed)
            {
                int points = mission.Tuning.civilianVoxelDamagePoints * count;
                mission.AddPoints(points, "Civilian damage", count);
                if (count > 0 && points < 0)
                    VoxelScorePopup.Show(Vector3.zero, points, VoxelScorePopup.Style.WeaponDamage);
            }
        }

        public static void ReportCivilianVehicleDestroyed(Vector3? position = null)
        {
            if (Active?.Tuning != null && !Active.IsComplete && !Active.IsFailed)
            {
                Active.CancelKillChain();
                Active.ChangeMultiplier(-Active.Tuning.civilianDestroyedMultiplierPenalty, "CIVILIAN DESTROYED", position);
                Active.AddPoints(Active.Tuning.civilianVehicleDestroyedPoints, "Civilian vehicles destroyed");
                if (Active.Tuning.civilianVehicleDestroyedPoints < 0)
                    VoxelScorePopup.Show(position ?? Vector3.zero, Active.Tuning.civilianVehicleDestroyedPoints,
                        VoxelScorePopup.Style.EnemyDestroyed);
            }
        }

        private void AddEnemyPoints(int points, string source, Component vehicle, int count = 1)
        {
            bool wasComplete = IsComplete;
            AddPoints(points, source, count);
            // Capture only the threshold-crossing enemy, never an earlier hit or a later cleanup detonation.
            if (!wasComplete && IsComplete) CompletionEnemy = vehicle;
        }

        private void AddPoints(int points, string source = "Other", int count = 1)
        {
            if (Tuning == null || IsComplete || IsFailed || points == 0)
                return;

            int before = Points;
            Points = Mathf.Max(0, Points + points);
            if (Points < before) lastScorePenaltyAt = Time.unscaledTime;
            Breakdown.Add(points > 0 ? VoxelMissionBreakdown.Group.ProgressGained : VoxelMissionBreakdown.Group.ProgressLost,
                source, Mathf.Abs(Points - before), count);
            if (!IsBossEncounter && Points >= Tuning.requiredPoints && !IsComplete)
                CompleteMission();
        }

        private void Update()
        {
            if (radarCoordinatesVisible && !IsComplete && !IsFailed && !VoxelPauseMenu.IsPaused &&
                !VoxelLoadingScreen.IsLoading && !VoxelBossIntroduction.PausesMission(this))
                radarStatusElapsed += Time.unscaledDeltaTime;
            TickCompletionSlowMotion();
            FlushVoxelPopup();
            for (int i = 0; i < multiplierFlights.Count;)
            {
                var flight = multiplierFlights[i];
                // Different reward types can arrive out of creation order.
                if (Time.unscaledTime - flight.startedAt < GetMultiplierHoldDuration(flight.reason) + MultiplierTravelDuration)
                { i++; continue; }
                lastMultiplierWasNegative = flight.amount < 0;
                multiplierPulseUntil = Time.unscaledTime + .32f;
                multiplierFlights.RemoveAt(i);
                // Keep longer-held rewards out of the displayed counter until their own arrival.
                float waiting = pendingVoxelChange;
                foreach (var pending in multiplierFlights) waiting += pending.amount;
                displayedMultiplierBonus = Mathf.Clamp(EffectiveTimeBonusMultiplier - waiting,
                    1f, Tuning != null ? Mathf.Max(1f, Tuning.maximumTimeMultiplier) : 1f);
            }
            if (!Application.isPlaying || Tuning == null || IsComplete || IsFailed ||
                (startCountdown != null && !startCountdown.IsComplete))
                return;

            AdvanceBonusClock(Time.deltaTime);
        }

        public void AdvanceBonusClock(float seconds)
        {
            if (Tuning == null || IsComplete || IsFailed || seconds <= 0 ||
                VoxelBossIntroduction.PausesMission(this) ||
                VoxelPauseMenu.IsPaused || (startCountdown != null && !startCountdown.IsComplete)) return;
            AdvanceKillChainClock(seconds);
            float countdownSeconds = Mathf.Min(RemainingTime, seconds);
            RemainingTime = Mathf.Max(0, RemainingTime - countdownSeconds);
            overtimeSeconds += seconds - countdownSeconds;
            // Start decay one full second after expiry. Keep the fractional second
            // even at the floor so later gains do not inherit old decay ticks.
            double ticks = System.Math.Floor(overtimeSeconds + .000001d);
            if (ticks < 1) return;
            overtimeSeconds = System.Math.Max(0, overtimeSeconds - ticks);
            float before = EffectiveTimeBonusMultiplier;
            EffectiveTimeBonusMultiplier = Mathf.Round(Mathf.Max(1f,
                before - (float)ticks * MultiplierDecayPerSecond) * 1000f) / 1000f;
            float lost = before - EffectiveTimeBonusMultiplier;
            if (lost > .0001f)
            {
                Breakdown.Add(VoxelMissionBreakdown.Group.MultiplierLost, "Timer decay", lost);
                DestructionMultiplierBonus = EffectiveTimeBonusMultiplier - StartingMultiplier;
                displayedMultiplierBonus = EffectiveTimeBonusMultiplier;
                multiplierPulseUntil = Time.unscaledTime + .32f;
                lastMultiplierWasNegative = true;
            }
        }

        private float StartingMultiplier => Tuning != null
            ? Mathf.Clamp(Tuning.timeBonusCurrencyMultiplier, 1f, Mathf.Max(1f, Tuning.maximumTimeMultiplier)) : 1f;

        private void CompleteMission()
        {
            if (IsComplete || IsFailed) return;
            BankPendingKillChains();
            IsComplete = true;
            if (rewardAwarded || Tuning == null)
                return;
            BeginCompletionSlowMotion();

            // Match the whole seconds displayed by the countdown. This bonus is
            // added after the live multiplier cap, so finishing early always counts.
            RemainingTimeBonusSeconds = TimeBonusAvailable ? Mathf.CeilToInt(RemainingTime) : 0;
            RemainingTimeMultiplierBonus = RemainingTimeBonusSeconds * CompletionMultiplierPerSecond;
            if (RemainingTimeMultiplierBonus > 0)
            {
                Breakdown.Add(VoxelMissionBreakdown.Group.MultiplierGained, "Time remaining", RemainingTimeMultiplierBonus);
            }
            BaseCurrencyEarned = Tuning.completionCurrencyAward;
            TotalCurrencyEarned = Mathf.Max(BaseCurrencyEarned, VoxelCurrencyState.MultiplyAndRound(BaseCurrencyEarned, FinalRewardMultiplier));
            TimeBonusCurrencyEarned = Mathf.Max(0, TotalCurrencyEarned - BaseCurrencyEarned);
            TotalCurrencyEarned += BonusCashEarned;
            VoxelCurrencyState.Add(TotalCurrencyEarned);
            rewardAwarded = true;
            displayedMultiplierBonus = EffectiveTimeBonusMultiplier;
            multiplierFlights.Clear();
            pendingVoxelChange = 0;
        }

        private void OnGUI()
        {
            if (VoxelLoadingScreen.IsLoading || VoxelBossIntroduction.PausesMission(this)) return;
            if (!Application.isPlaying || Tuning == null || VoxelPlayerDeathScreen.IsShowing)
                return;

            float hudAlpha = VoxelStartCountdown.CurrentGameplayHudAlpha;
            if (hudAlpha <= 0f)
                return;

            Color previousColor = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, hudAlpha);

            // Keep the completed objective through road clearing, then cross-fade on arrival.
            float arrivalFade = bossArrivedAt < 0f ? 0f : Mathf.SmoothStep(0f, 1f,
                (Time.unscaledTime - bossArrivedAt) / .8f);
            if (IsBossEncounter && !IsComplete && !IsFailed && arrivalFade < 1f)
            {
                var objectiveArea = VoxelRadarObjectiveHud.Area(Screen.width);
                VoxelRadarObjectiveHud.Draw(objectiveArea, hudAlpha * (1f - arrivalFade),
                    radarDestroyedAt >= 0f, radarStatusElapsed, radarCoordinatesVisible);
                PercentageScreenPosition = objectiveArea.center;
                if (missionBoss == null)
                {
                    DrawMultiplier(objectiveArea, hudAlpha);
                    DrawKillChain(objectiveArea, hudAlpha);
                    GUI.color = previousColor;
                    return;
                }
            }
            if (IsBossEncounter && missionBoss != null && !IsComplete) hudAlpha *= arrivalFade;
            GUI.color = new Color(1f, 1f, 1f, hudAlpha);

            bool compactBossHud = IsBossEncounter && (missionBoss != null || IsComplete);
            var area = GetMissionHudArea(compactBossHud);
            DrawMissionHeader(area, compactBossHud, hudAlpha);

            DrawMultiplier(area, hudAlpha);
            DrawKillChain(area, hudAlpha);
            GUI.color = previousColor;
        }

    }
}
