using System.Collections;
using UnityEngine;

namespace MOBASkill {
    public class MoveImpact : IImpactEffect {
        private SkillData data;

        public void Execute(SkillDeployer deployer) {
            data = deployer.SkillData;
            GameObject indicator = GameObject.Find(data.skillIndicator);
            if (indicator == null) {
                return;
            }
            Transform endTf = indicator.transform.Find("endPos");
            if (endTf != null) {
                deployer.StartCoroutine(DisplacementOccurred(endTf.position));
            }
        }

        private IEnumerator DisplacementOccurred(Vector3 pos) {
            while (data.owner != null && Vector3.Distance(data.owner.transform.position, pos) > 0.5f) {
                data.owner.transform.position =
                    Vector3.MoveTowards(data.owner.transform.position, pos, 10 * Time.deltaTime);
                yield return null;
            }
        }
    }
}
