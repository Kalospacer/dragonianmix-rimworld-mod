using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace DragonianMix
{
    public class DRMCompShieldProp : CompProperties_Shield
    {
        public DRMCompShieldProp()
        {
            compClass = typeof(DRMCompShield);
            blocksRangedWeapons = false;
            energyOnReset = 0.2f;
            energyLossPerDamage = 0.01f;
            startingTicksToReset = 600;
        }
    }

    public class DRMCompShield : CompShield
    {
        private bool modulesInitialized;
        private float rawEnergyMax;
        private float rechargeRate;
        private int adaptiveLevel;
        private DamageDef adaptedDamage;

        public bool HasCore { get; private set; }
        public bool IsAdaptive { get; private set; }
        public float HardenedCap { get; private set; }
        public DamageDef AdaptedDamage => adaptedDamage;
        public float EnergyMax => rawEnergyMax * (HardenedCap > 0f ? 0.5f : 1f);
        private float EnergyGainPerTick => rechargeRate / 60f;

        private void EnsureModulesInitialized()
        {
            if (!modulesInitialized) Notify_ModulesChanged();
        }

        public void Notify_ModulesChanged(bool initializeEnergy = false)
        {
            bool hadCore = HasCore;
            HasCore = false;
            IsAdaptive = false;
            HardenedCap = 0f;
            rawEnergyMax = 0f;
            rechargeRate = 0f;

            if (parent is Pawn pawn && pawn.health?.hediffSet?.hediffs != null)
            {
                bool functionalModuleFound = false;
                foreach (Hediff hediff in pawn.health.hediffSet.hediffs)
                {
                    if (!(hediff is HediffShield_Implant implant)) continue;
                    HediffCompShield shieldComp = implant.TryGetComp<HediffCompShield>();
                    if (shieldComp == null) continue;

                    HediffShieldCompProperties module = shieldComp.Props;
                    implant.Active = !module.FunctionalModule || !functionalModuleFound;
                    if (!implant.Active) continue;

                    functionalModuleFound |= module.FunctionalModule;
                    HasCore |= module.CanFunction;
                    IsAdaptive |= module.Adaptive;
                    HardenedCap += module.Hardened / 100f;

                    HediffStage stage = implant.CurStage;
                    if (stage?.statOffsets != null)
                    {
                        rawEnergyMax += stage.statOffsets.GetStatOffsetFromList(StatDefOf.EnergyShieldEnergyMax);
                        rechargeRate += stage.statOffsets.GetStatOffsetFromList(StatDefOf.EnergyShieldRechargeRate);
                    }
                }
            }

            modulesInitialized = true;
            if (initializeEnergy && !hadCore && HasCore) energy = EnergyMax;
            else if (HasCore) energy = Mathf.Min(energy, EnergyMax);
            else energy = 0f;
        }

        internal void TryApplyLegacyEnergy(float migratedEnergy)
        {
            EnsureModulesInitialized();
            if (HasCore && energy <= 0f && migratedEnergy > 0f)
            {
                energy = Mathf.Min(migratedEnergy, EnergyMax);
            }
        }

        public override void CompTick()
        {
            EnsureModulesInitialized();
            if (!HasCore)
            {
                energy = 0f;
                return;
            }

            if (ShieldState == ShieldState.Resetting)
            {
                ticksToReset--;
                if (ticksToReset <= 0) ResetShield();
            }
            else if (ShieldState == ShieldState.Active)
            {
                energy = Mathf.Min(energy + EnergyGainPerTick, EnergyMax);
            }
        }

        private void ResetShield()
        {
            if (parent.Spawned)
            {
                SoundDefOf.EnergyShield_Reset.PlayOneShot(new TargetInfo(parent.Position, parent.Map));
                FleckMaker.ThrowLightningGlow(parent.TrueCenter(), parent.Map, 3f);
            }

            ticksToReset = -1;
            energy = Mathf.Min(Props.energyOnReset, EnergyMax);
        }

        public override void PostPreApplyDamage(ref DamageInfo dinfo, out bool absorbed)
        {
            absorbed = false;
            EnsureModulesInitialized();
            if (!HasCore || !(parent is Pawn pawn)) return;

            // 保持原玩法：服装护盾优先。不可再 GetComp<CompShield>()，那会取到自己。
            if (pawn.apparel != null)
            {
                foreach (Apparel apparel in pawn.apparel.WornApparel)
                {
                    CompShield shield = apparel.GetComp<CompShield>();
                    if (shield == null) continue;
                    shield.PostPreApplyDamage(ref dinfo, out absorbed);
                    if (absorbed) return;
                }
            }
            if (ShieldState != ShieldState.Active) return;
            if (dinfo.Def == DamageDefOf.EMP)
            {
                BreakShield();
                return;
            }
            float previousEnergy = energy;
            float cost = dinfo.Amount * Props.energyLossPerDamage;
            if (HardenedCap > 0f) cost = Mathf.Min(cost, HardenedCap);
            else if (IsAdaptive)
            {
                if (dinfo.Def == adaptedDamage)
                {
                    cost *= 1.2f - 0.2f * adaptiveLevel;
                    adaptiveLevel = Mathf.Min(adaptiveLevel + 1, 5);
                }
                else
                {
                    cost *= 1.2f;
                    adaptedDamage = dinfo.Def;
                    adaptiveLevel = 1;
                }
            }
            energy -= cost;
            if (energy < 0f)
            {
                BreakShield();
                absorbed = !(dinfo.Amount * Props.energyLossPerDamage > previousEnergy * 2f && previousEnergy < EnergyMax / 2f);
            }
            else
            {
                AbsorbFx(dinfo);
                absorbed = true;
            }
        }

        private void AbsorbFx(DamageInfo damage)
        {
            if (parent.Spawned)
            {
                SoundDefOf.EnergyShield_AbsorbDamage.PlayOneShot(new TargetInfo(parent.Position, parent.Map));
                Vector3 direction = Vector3Utility.HorizontalVectorFromAngle(damage.Angle);
                Vector3 loc = parent.TrueCenter() + direction.RotatedBy(180f) * 0.5f;
                float scale = Mathf.Min(10f, 2f + damage.Amount / 10f);
                FleckMaker.Static(loc, parent.Map, FleckDefOf.ExplosionFlash, scale);
                for (int i = 0; i < (int)scale; i++)
                {
                    FleckMaker.ThrowDustPuff(loc, parent.Map, Rand.Range(0.8f, 1.2f));
                }
            }

            KeepDisplaying();
        }

        private void BreakShield()
        {
            if (parent.Spawned)
            {
                EffecterDefOf.Shield_Break.SpawnAttached(parent, parent.MapHeld, Mathf.Lerp(Props.minDrawSize, Props.maxDrawSize, energy));
                FleckMaker.Static(parent.TrueCenter(), parent.Map, FleckDefOf.ExplosionFlash, 12f);
                for (int i = 0; i < 6; i++)
                {
                    FleckMaker.ThrowDustPuff(parent.TrueCenter() + Vector3Utility.HorizontalVectorFromAngle(Rand.Range(0, 360)) * Rand.Range(0.3f, 0.6f), parent.Map, Rand.Range(0.8f, 1.2f));
                }
            }
            energy = 0f;
            ticksToReset = Props.startingTicksToReset;
        }

        public override void PostDraw()
        {
            EnsureModulesInitialized();
            if (HasCore) base.PostDraw();
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            EnsureModulesInitialized();
            if (HasCore && parent.Faction == Faction.OfPlayer && Find.Selector.SingleSelectedThing == parent)
            {
                yield return new Gizmo_PlasmaShieldStatus { shield = this };
            }
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref adaptiveLevel, "adaptiveLevel");
            Scribe_Defs.Look(ref adaptedDamage, "adaptedDamage");

            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                float legacyEnergy = -1f;
                Scribe_Values.Look(ref legacyEnergy, "Energy", -1f);
                if (legacyEnergy > 0f && energy <= 0f)
                {
                    energy = legacyEnergy / 100f;
                }
            }

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                modulesInitialized = false;
                Notify_ModulesChanged();
            }
        }
    }
}
