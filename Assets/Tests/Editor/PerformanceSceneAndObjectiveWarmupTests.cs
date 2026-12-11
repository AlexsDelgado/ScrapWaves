using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class PerformanceSceneAndObjectiveWarmupTests
{
    [Test]
    public void RetryResolvesToTheCurrentActiveScene()
    {
        Assert.That(SceneNavigation.GetSceneName(SceneDestination.Retry),
            Is.EqualTo(SceneManager.GetActiveScene().name));
    }

    [Test]
    public void FollowBrainCannotBeRecreatedWhileQuitting()
    {
        int countBefore = UnityEngine.Object.FindObjectsByType<EnemyFollowBrain>(FindObjectsSortMode.None).Length;
        var root = new GameObject("Follow brain fixture");
        var followerRoot = new GameObject("Follower fixture");
        followerRoot.SetActive(false);
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        const BindingFlags statics = BindingFlags.Static | BindingFlags.NonPublic;
        try
        {
            var brain = root.AddComponent<EnemyFollowBrain>();
            typeof(EnemyFollowBrain).GetMethod("OnApplicationQuit", instance).Invoke(brain, null);
            UnityEngine.Object.DestroyImmediate(root);

            EnemyFollowBrain.EnsureExistsAndRegister(followerRoot.AddComponent<SimpleFollow>());
            Assert.That(UnityEngine.Object.FindObjectsByType<EnemyFollowBrain>(FindObjectsSortMode.None).Length,
                Is.EqualTo(countBefore));
        }
        finally
        {
            typeof(EnemyFollowBrain).GetMethod("ResetShutdownState", statics).Invoke(null, null);
            if (root != null) UnityEngine.Object.DestroyImmediate(root);
            UnityEngine.Object.DestroyImmediate(followerRoot);
        }
    }

    [Test]
    public void WarmingAnUnregisteredObjectiveCreatesOnlyOneInactiveInstancePerRequest()
    {
        var root = new GameObject("Pool fixture");
        var prefab = new GameObject("Elite fixture");
        prefab.SetActive(false);
        try
        {
            EnemyPoolRegistry registry = root.AddComponent<EnemyPoolRegistry>();
            var parent = new GameObject("Pooled stock").transform;
            parent.SetParent(root.transform);
            typeof(EnemyPoolRegistry).GetField("_container", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(registry, parent);
            var warmOne = (Func<GameObject, bool>)typeof(EnemyPoolRegistry)
                .GetMethod("TryWarmOne", BindingFlags.Instance | BindingFlags.NonPublic)
                .CreateDelegate(typeof(Func<GameObject, bool>), registry);

            Assert.That(warmOne(prefab), Is.True);
            Assert.That(parent.childCount, Is.EqualTo(1));
            Assert.That(parent.GetChild(0).gameObject.activeSelf, Is.False);
            Assert.That(registry.TotalLeased, Is.Zero);
            for (int stock = 2; stock <= 8; stock++)
            {
                Assert.That(warmOne(prefab), Is.True);
                Assert.That(parent.childCount, Is.EqualTo(stock));
            }
            Assert.That(warmOne(prefab), Is.False);
            Assert.That(parent.childCount, Is.EqualTo(8));
            Assert.That(registry.TotalLeased, Is.Zero);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
            UnityEngine.Object.DestroyImmediate(prefab);
        }
    }
}
