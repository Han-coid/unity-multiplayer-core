using System.Collections;
using UnityEngine;

namespace MOBASkill {
    public class DamageImpact : IImpactEffect {
        private SkillData data;

        public void Execute(SkillDeployer deployer) {
            data = deployer.SkillData;
            deployer.StartCoroutine(RepeatDamage(deployer));
        }

        private IEnumerator RepeatDamage(SkillDeployer deployer) {
            float atkTime = 0;
            do {
                yield return new WaitForSeconds(data.attackInterval);
                float realDamage = data.attackNum;
                bool isCrit = false;
                switch (data.disappearType) {
                    case DisappearType.CheckOver:
                        if (data.attackTargets != null && data.attackTargets.Length > 0) {
                            foreach (var e in data.attackTargets) {
                                if (e != null && e.TryGetComponent<ISkillCharacter>(out var target)) {
                                    target.BeHit(realDamage, false);
                                }
                            }
                            deployer.Destroy();
                        }
                        break;
                    case DisappearType.TimeOver:
                        if (data.attackTargets != null) {
                            foreach (var e in data.attackTargets) {
                                if (e != null && e.TryGetComponent<ISkillCharacter>(out var target)) {
                                    target.BeHit(realDamage, data.skillId == 0 && isCrit);
                                }
                            }
                        }
                        break;
                }

                atkTime += data.attackInterval;
                deployer.CalculateTargets();
            } while (atkTime <= data.durationTime);
        }
    }
}
