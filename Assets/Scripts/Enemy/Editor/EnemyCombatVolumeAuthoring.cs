#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class EnemyCombatVolumeAuthoring
{
    private const string Gameplay = "Assets/Scenes/GameplayScene.unity";
    private static readonly string[] BaseEnemies = { "EnemyPro", "Drone", "Chaser" };
    private static readonly string[] FullRoster =
    {
        "EnemyPro", "Drone", "Chaser", "Slime (variant)", "Drone (variant)", "Chaser (variant)",
        "Slime_Elite", "Drone_Elite", "Chaser_Elite", "Stalker", "Destroyer_Boss", "Boss", "Boss_2", "Enemy"
    };

    // Deliberate, idempotent migration. Runtime does not create colliders on pooled units.
    public static void AuthorPilot() => AuthorPrefabs(BaseEnemies);

    [MenuItem("ScrapWaves/Enemies/Author Combat Volumes")]
    public static void AuthorRoster()
    {
        AuthorPrefabs(FullRoster);
        Scene scene = SceneManager.GetSceneByPath(Gameplay);
        if (scene.isLoaded && scene.isDirty)
            throw new InvalidOperationException("Save GameplayScene before migrating its authored tutorial enemies.");
        bool opened = !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene(Gameplay, OpenSceneMode.Additive);
        try
        {
            bool changed = false;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                Transform tutorial = root.name == "TutorialWorld" ? root.transform : root.transform.Find("TutorialWorld");
                if (tutorial == null) continue;
                foreach (EnemyHealth enemy in tutorial.GetComponentsInChildren<EnemyHealth>(true))
                    if (enemy.TryGetComponent<EnemyContactDamage>(out _) && Author(enemy.gameObject)) changed = true;
            }
            if (changed) EditorSceneManager.SaveScene(scene);
        }
        finally
        {
            if (opened) EditorSceneManager.CloseScene(scene, true);
        }
    }

    private static void AuthorPrefabs(IEnumerable<string> names)
    {
        foreach (string name in names)
        {
            string path = $"Assets/Prefabs/{name}.prefab";
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try { if (Author(root)) PrefabUtility.SaveAsPrefabAsset(root, path); }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
    }

    private static bool Author(GameObject root)
    {
        if (root.TryGetComponent<EnemyCombatVolumes>(out _)) return false;

        // Use the existing art-fitted torso boxes as neutral sizing references. The secondary
        // movement and cosmetic colliders are deliberately not treated as part of the silhouette.
        Collider[] sources;
        if (root.GetComponent<GigaWormBehavior>() != null)
        {
            Transform segments = root.transform.Find("SegmentColliders");
            sources = segments.GetComponentsInChildren<BoxCollider>(true).Cast<Collider>()
                .Concat(root.transform.Find("Head").GetComponents<SphereCollider>()).ToArray();
        }
        else
        {
            Collider body = root.GetComponent<BoxCollider>();
            if (body == null) body = root.GetComponent<SphereCollider>();
            if (body == null) body = root.GetComponent<CharacterController>();
            if (body == null) throw new InvalidOperationException($"No authored body collider on {root.name}.");
            sources = new[] { body };
        }

        if (sources.Length == 0) throw new InvalidOperationException($"No authored volumes on {root.name}.");
        var hurtboxes = new List<Collider>();
        var contact = new List<Collider>();
        foreach (Collider source in sources)
        {
            // The Stalker's head already carries its direct-damage multiplier. Do not
            // wrap it in a generic outer collider that would intercept the weak hit.
            if (source.GetComponent<EnemyDamageHitZone>() != null)
                hurtboxes.Add(source);
            else
                hurtboxes.Add(CloneVolume(source, "Weapon Hurtbox", 1.08f, root.layer));
            contact.Add(CloneVolume(source, "Contact Hitbox", .87f, root.layer));
        }
        // Preserve existing independently gated boss weakpoints in the weapon channel.
        foreach (DestroyerMouthWeakPoint mouth in root.GetComponentsInChildren<DestroyerMouthWeakPoint>(true))
            foreach (Collider collider in mouth.GetComponents<Collider>())
                hurtboxes.Add(collider);
        root.AddComponent<EnemyCombatVolumes>().Configure(hurtboxes.ToArray(), contact.ToArray());
        return true;
    }

    private static Collider CloneVolume(Collider source, string name, float scale, int layer)
    {
        var child = new GameObject(name) { layer = layer };
        child.transform.SetParent(source.transform, false);
        Collider result;
        if (source is BoxCollider box)
        {
            var volume = child.AddComponent<BoxCollider>();
            volume.center = box.center;
            volume.size = box.size * scale;
            result = volume;
        }
        else if (source is SphereCollider sphere)
        {
            var volume = child.AddComponent<SphereCollider>();
            volume.center = sphere.center;
            volume.radius = sphere.radius * scale;
            result = volume;
        }
        else if (source is CharacterController controller)
        {
            var volume = child.AddComponent<CapsuleCollider>();
            volume.center = controller.center;
            volume.radius = controller.radius * scale;
            volume.height = controller.height * scale;
            result = volume;
        }
        else throw new InvalidOperationException($"Unsupported source geometry: {source.GetType()}.");
        result.isTrigger = true;
        return result;
    }
}
#endif
