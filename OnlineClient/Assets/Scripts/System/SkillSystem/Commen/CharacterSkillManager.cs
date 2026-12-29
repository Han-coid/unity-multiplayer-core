using System.Collections;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace MOBASkill {
    public class SkillDataArray {
        public SkillData[] skillArray;
    }

    public class CharacterSkillManager : MonoBehaviour {
        public SkillData[] Skills = new SkillData[0];

        private void Awake() {
            Addressables.LoadAssetAsync<TextAsset>("Assets/AB/Skill/SkillData.json").Completed += (handle) => {
                if (handle.Status != AsyncOperationStatus.Succeeded || handle.Result == null) {
                    return;
                }
                SkillDataArray dataArray = JsonUtility.FromJson<SkillDataArray>(handle.Result.text);
                Skills = dataArray?.skillArray ?? new SkillData[0];
                foreach (var s in Skills) {
                    InitSkill(s);
                }
            };
        }

        private void InitSkill(SkillData data) {
            if (data == null || string.IsNullOrEmpty(data.prefabName)) {
                return;
            }
            Addressables.LoadAssetAsync<GameObject>("Assets/AB/Skill/SkillPrefab/" + data.prefabName + ".prefab")
                .Completed += (go) => {
                    if (go.Status == AsyncOperationStatus.Succeeded) {
                        data.skillPrefab = go.Result;
                    }
                };
            if (!string.IsNullOrEmpty(data.skillIconName)) {
                Addressables.LoadAssetAsync<Sprite>("Assets/AB/Skill/SkillIcon/" + data.skillIconName + ".png")
                    .Completed += (sprite) => {
                        if (sprite.Status == AsyncOperationStatus.Succeeded) {
                            data.skillIcon = sprite.Result;
                        }
                    };
            }
            data.owner = gameObject;
        }

        public SkillData PrepareSkill(int id) {
            if (Skills == null) {
                return null;
            }
            SkillData target = null;
            foreach (var s in Skills) {
                if (s != null && s.skillId == id) {
                    target = s;
                    break;
                }
            }

            if (target != null && target.cdRemain <= 0 && target.skillPrefab != null) {
                return target;
            }
            return null;
        }

        public void GenerateSkill(SkillData data) {
            if (data == null || data.skillPrefab == null) {
                return;
            }
            GameObject skillgo = Instantiate(data.skillPrefab, transform.position, transform.rotation);
            Destroy(skillgo, data.durationTime);
            SkillDeployer deployer = skillgo.GetComponent<SkillDeployer>();
            if (deployer != null) {
                deployer.SkillData = data;
                deployer.DeploySkill();
            }
            StartCoroutine(CoolTimeDown(data));
        }

        private IEnumerator CoolTimeDown(SkillData data) {
            data.cdRemain = data.skillCd;
            while (data.cdRemain > 0) {
                yield return new WaitForSeconds(1f);
                data.cdRemain -= 1;
            }
        }

        public void SkillLevelUp(int id) {
            if (Skills == null) {
                return;
            }
            foreach (SkillData s in Skills) {
                if (s != null && s.skillId == id) {
                    s.level += 1;
                }
            }
        }
    }
}