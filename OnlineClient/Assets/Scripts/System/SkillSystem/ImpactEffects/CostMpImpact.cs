namespace MOBASkill {
    public interface ISkillCharacter {
        float Mp { get; set; }
        void BeHit(float damage, bool isCrit);
    }

    public class CostMpImpact : IImpactEffect {
        public void Execute(SkillDeployer deployer) {
            SkillData data = deployer.SkillData;
            if (data.owner != null && data.owner.TryGetComponent<ISkillCharacter>(out var character)) {
                character.Mp -= data.costMp;
            }
        }
    }
}
