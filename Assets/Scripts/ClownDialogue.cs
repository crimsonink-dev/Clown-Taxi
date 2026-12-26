using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClownTaxi.Runtime
{
    public static class ClownDialogue
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Apply();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Apply();

        private static void Apply()
        {
            TextAsset[] files = Resources.LoadAll<TextAsset>("Dialogue");
            foreach (PassengerNpc npc in Object.FindObjectsByType<PassengerNpc>(FindObjectsInactive.Include))
                foreach (TextAsset file in files)
                {
                    if (!npc.name.EndsWith(" " + file.name))
                        continue;
                    foreach (NpcInteraction interaction in npc.GetComponentsInChildren<NpcInteraction>(true))
                        JsonUtility.FromJsonOverwrite(file.text, interaction);
                    foreach (PassengerDialogue dialogue in npc.GetComponentsInChildren<PassengerDialogue>(true))
                        JsonUtility.FromJsonOverwrite(file.text, dialogue);
                }
        }
    }
}
