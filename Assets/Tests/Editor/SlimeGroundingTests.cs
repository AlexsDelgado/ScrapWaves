using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class SlimeGroundingTests
{
    [TestCase("EnemyPro")]
    [TestCase("Slime (variant)")]
    [TestCase("Slime_Elite")]
    public void SpawnedSlimeTouchesDownButStillHops(string prefab)
    {
        var slime = (GameObject)PrefabUtility.InstantiatePrefab(
            AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/{prefab}.prefab"));
        try
        {
            const float floorY = 1000f;
            SpawnGroundUtility.SeatAboveSurface(slime.transform, Vector3.up * floorY, 0f);
            Physics.SyncTransforms();

            Assert.That(slime.GetComponent<BoxCollider>().bounds.min.y, Is.EqualTo(floorY).Within(.01f));
            Assert.That(MeshBottomAt(slime, 0f), Is.EqualTo(floorY).Within(.02f));
            Assert.That(MeshBottomAt(slime, .5f), Is.GreaterThan(floorY + .15f));
            Assert.That(MeshBottomAt(slime, 1f), Is.EqualTo(floorY).Within(.02f));
        }
        finally { Object.DestroyImmediate(slime); }
    }

    [Test]
    public void AuthoredTutorialSlimesHaveTheirSolidColliderAtTheLandingPose()
    {
        const string path = "Assets/Scenes/GameplayScene.unity";
        Scene scene = SceneManager.GetSceneByPath(path);
        bool opened = !scene.isLoaded;
        if (opened)
            scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        try
        {
            var slimes = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<EnemyCombatVolumes>(true))
                .Where(enemy => enemy.name.StartsWith("3 - Moving slime ")
                    && enemy.GetComponentInChildren<Animator>(true)?.runtimeAnimatorController?.name == "SlimeHop")
                .ToArray();
            Assert.That(slimes.Length, Is.EqualTo(4));
            foreach (EnemyCombatVolumes slime in slimes)
            {
                BoxCollider support = slime.GetComponent<BoxCollider>();
                Assert.That(support.isTrigger, Is.False, slime.name);
                Vector3 bottom = support.center - Vector3.up * support.size.y * .5f;
                Assert.That(MeshBottomAt(slime.gameObject, 0f),
                    Is.EqualTo(support.transform.TransformPoint(bottom).y).Within(.02f), slime.name);
            }
        }
        finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
    }

    private static float MeshBottomAt(GameObject slime, float phase)
    {
        var animator = slime.GetComponentInChildren<Animator>(true);
        var meshRenderer = slime.GetComponentInChildren<SkinnedMeshRenderer>(true);
        var clip = animator.runtimeAnimatorController.animationClips.Single();
        var mesh = new Mesh();
        AnimationMode.StartAnimationMode();
        try
        {
            AnimationMode.BeginSampling();
            try { AnimationMode.SampleAnimationClip(animator.gameObject, clip, clip.length * phase); }
            finally { AnimationMode.EndSampling(); }
            meshRenderer.BakeMesh(mesh);
            return mesh.vertices.Min(v => meshRenderer.transform.TransformPoint(v).y);
        }
        finally
        {
            AnimationMode.StopAnimationMode();
            Object.DestroyImmediate(mesh);
        }
    }
}
