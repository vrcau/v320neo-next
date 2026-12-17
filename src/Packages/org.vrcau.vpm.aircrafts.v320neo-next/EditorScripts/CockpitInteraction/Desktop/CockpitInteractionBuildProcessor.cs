using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;
using VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction;
using VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction.Desktop;

namespace VAU.V320NeoNext.Editor.CockpitInteraction.Desktop
{
    /// <summary>
    /// Runs before UdonSharp serialization (-2000) in both PlayMode and World Builds.
    /// Resolves AvionicsBus string keys and extracts all cockpit proxy colliders to near-origin.
    /// </summary>
    public sealed class CockpitInteractionBuildProcessor : IProcessSceneWithReport
    {
        public const string ProxiesContainerName = "__CockpitInteractionProxies__";

        public int callbackOrder => -2000;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            var registries = FindAllInScene<CockpitControlRegistry>(scene);
            if (registries.Length == 0) return;

            var interactors = FindAllInScene<DesktopCockpitInteractor>(scene);

            GameObject container = GameObject.Find(ProxiesContainerName);
            if (container == null)
            {
                container = new GameObject(ProxiesContainerName);
                SceneManager.MoveGameObjectToScene(container, scene);
            }

            container.transform.SetPositionAndRotation(DesktopProxyCockpitBuilder.DefaultProxyWorldOrigin, Quaternion.identity);
            container.transform.localScale = Vector3.one;

            bool isBuildPipeline = report != null;
            for (int i = 0; i < registries.Length; i++)
            {
                CockpitControlRegistry registry = registries[i];
                DesktopCockpitInteractor matchingInteractor = FindMatchingDesktopInteractor(registry, interactors);
                DesktopProxyCockpitBuilder.BuildForAircraft(
                    registry,
                    matchingInteractor,
                    container.transform,
                    isBuildPipeline);
            }
        }

        private static DesktopCockpitInteractor FindMatchingDesktopInteractor(
            CockpitControlRegistry registry,
            DesktopCockpitInteractor[] interactors)
        {
            for (int i = 0; i < interactors.Length; i++)
            {
                if (interactors[i] != null && interactors[i].registry == registry)
                {
                    return interactors[i];
                }
            }

            return null;
        }

        private static T[] FindAllInScene<T>(Scene scene) where T : Component
        {
            var roots = scene.GetRootGameObjects();
            var results = new System.Collections.Generic.List<T>();
            for (int i = 0; i < roots.Length; i++)
            {
                results.AddRange(roots[i].GetComponentsInChildren<T>(true));
            }
            return results.ToArray();
        }
    }
}
