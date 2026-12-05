using Verse;

namespace DragonianMix
{
    public class HediffShieldCompProperties : HediffCompProperties
    {
        public bool CanFunction;
        public bool FunctionalModule;
        public bool Adaptive;
        public int Hardened;

        public HediffShieldCompProperties()
        {
            compClass = typeof(HediffCompShield);
        }
    }

    public class HediffCompShield : HediffComp
    {
        public HediffShieldCompProperties Props => (HediffShieldCompProperties)props;
    }

    public class HediffShield_Implant : Hediff_Implant
    {
        private float legacyEnergy = -1f;

        // 有效状态由组件按已安装模块的顺序推算，不是第二份运行时状态。
        public bool Active { get; internal set; } = true;
        public override string Label => Active ? base.Label : base.Label + " (" + "DRMShieldDisabled".Translate() + ")";

        public override void PostAdd(DamageInfo? dinfo)
        {
            base.PostAdd(dinfo);
            pawn?.GetComp<DRMCompShield>()?.Notify_ModulesChanged(initializeEnergy: true);
        }

        public override void PostRemoved()
        {
            base.PostRemoved();
            pawn?.GetComp<DRMCompShield>()?.Notify_ModulesChanged();
        }

        public override void ExposeData()
        {
            base.ExposeData();

            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                Scribe_Values.Look(ref legacyEnergy, "CurrentEnergy", -1f);
            }
            else if (Scribe.mode == LoadSaveMode.PostLoadInit && legacyEnergy > 0f)
            {
                pawn?.GetComp<DRMCompShield>()?.TryApplyLegacyEnergy(legacyEnergy / 100f);
                legacyEnergy = -1f;
            }
        }
    }
}
