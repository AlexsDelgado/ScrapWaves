using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public class GuideObjectiveBeaconTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private Scene _scene;
    private GuideArrow _arrow;
    private Transform _table, _exit;

    [SetUp]
    public void SetUp()
    {
        _scene = EditorSceneManager.NewPreviewScene();
        _arrow = Make("Guide").AddComponent<GuideArrow>();
        _table = Make("Crafting").transform;
        _exit = Make("Exit").transform;
        _table.position = new Vector3(3, 11, 9);
        _exit.position = new Vector3(30, 24, 12);
        Set("_showObjectiveBeacon", true);
        var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/GameFeel/Shaders/GuideObjectiveBeacon.shader");
        Assert.That(shader, Is.Not.Null);
        Set("_beaconShader", shader);
    }

    [TearDown]
    public void TearDown()
    {
        if (_arrow != null)
            Object.DestroyImmediate(_arrow.gameObject);
        EditorSceneManager.ClosePreviewScene(_scene);
    }

    [Test]
    public void ShowRetargetAndHideReuseOneVerticalBeacon()
    {
        Assert.That(Beacon(), Is.Null);
        _arrow.Show(_table);
        GameObject beam = Beacon();
        Assert.That(beam, Is.Not.Null);
        Assert.That(beam.activeSelf, Is.True);
        Assert.That(beam.transform.position, Is.EqualTo(_table.position + Vector3.up * .13f));
        Assert.That(beam.transform.rotation, Is.EqualTo(Quaternion.identity));
        Assert.That(beam.GetComponent<Light>(), Is.Null);
        Assert.That(beam.GetComponent<Collider>(), Is.Null);
        _arrow.Show(_exit);
        Assert.That(Beacon(), Is.SameAs(beam));
        Assert.That(beam.transform.position, Is.EqualTo(_exit.position + Vector3.up * .13f));
        _arrow.Hide();
        Assert.That(beam.activeSelf, Is.False);
    }

    [Test]
    public void DestroyedObjectiveClearsArrowAndBeacon()
    {
        _arrow.Show(_table);
        GameObject beam = Beacon();
        Object.DestroyImmediate(_table.gameObject);
        typeof(GuideArrow).GetMethod("LateUpdate", Private).Invoke(_arrow, null);
        Assert.That(_arrow.Target == null, Is.True);
        Assert.That(beam.activeSelf, Is.False);
    }

    [Test]
    public void PrototypeToggleLeavesArrowFunctionalWithoutBeacon()
    {
        Set("_showObjectiveBeacon", false);
        _arrow.Show(_table);
        Assert.That(_arrow.Target, Is.SameAs(_table));
        Assert.That(Beacon(), Is.Null);
    }

    [Test]
    public void BeamFadesInThreeDimensionsWithoutHidingTheArrowAndReturnsWhenBackingAway()
    {
        var playerObject = Make("Proximity test player");
        playerObject.SetActive(false);
        var player = playerObject.AddComponent<PlayerMovement>();
        FieldInfo playerInstance = typeof(PlayerMovement).GetField("s_Instance", BindingFlags.Static | BindingFlags.NonPublic);
        object original = playerInstance.GetValue(null);
        playerInstance.SetValue(null, player);
        MethodInfo update = typeof(GuideArrow).GetMethod("LateUpdate", Private);
        try
        {
            typeof(GuideArrow).GetMethod("Awake", Private).Invoke(_arrow, null);
            player.transform.position = _table.position + Vector3.down * 12f;
            _arrow.Show(_table);
            GameObject beam = Beacon();
            Assert.That(beam.activeSelf, Is.True);
            Assert.That(Opacity(beam), Is.EqualTo(1f));

            player.transform.position = _table.position + Vector3.down * 7.5f;
            update.Invoke(_arrow, null);
            Assert.That(Opacity(beam), Is.EqualTo(.5f).Within(.001f));

            player.transform.position = _table.position + Vector3.right * 3f;
            update.Invoke(_arrow, null);
            Assert.That(beam.activeSelf, Is.False);
            Assert.That(Opacity(beam), Is.Zero);
            Assert.That(_arrow.Target, Is.SameAs(_table));

            player.transform.position = _table.position + Vector3.right * 7.5f;
            update.Invoke(_arrow, null);
            Assert.That(Beacon(), Is.SameAs(beam));
            Assert.That(beam.activeSelf, Is.True);
            Assert.That(Opacity(beam), Is.EqualTo(.5f).Within(.001f));
        }
        finally { playerInstance.SetValue(null, original); }
    }

    [Test]
    public void BatteryUsesItsOwnFadeDistancesAndStaysHiddenWhenCollected()
    {
        var playerObject = Make("Proximity test player");
        playerObject.SetActive(false);
        var player = playerObject.AddComponent<PlayerMovement>();
        var objective = Make("Exit objective").AddComponent<LevelExitObjective>();
        var battery = Make("Battery").AddComponent<KeyPickup>();
        FieldInfo playerInstance = typeof(PlayerMovement).GetField("s_Instance", BindingFlags.Static | BindingFlags.NonPublic);
        PropertyInfo objectiveInstance = typeof(LevelExitObjective).GetProperty("Instance");
        object originalPlayer = playerInstance.GetValue(null);
        object originalObjective = objectiveInstance.GetValue(null);
        playerInstance.SetValue(null, player);
        objectiveInstance.SetValue(null, objective);
        MethodInfo update = typeof(KeyPickup).GetMethod("LateUpdate", Private);
        try
        {
            typeof(KeyPickup).GetField("_beaconShader", Private).SetValue(battery,
                AssetDatabase.LoadAssetAtPath<Shader>("Assets/GameFeel/Shaders/GuideObjectiveBeacon.shader"));
            typeof(KeyPickup).GetField("_beaconFullDistance", Private).SetValue(battery, 10f);
            typeof(KeyPickup).GetField("_beaconHiddenDistance", Private).SetValue(battery, 2f);
            player.transform.position = battery.transform.position + Vector3.right * 6f;
            update.Invoke(battery, null);
            GameObject beam = Beacon();
            Assert.That(beam.activeSelf, Is.True);
            Assert.That(Opacity(beam), Is.EqualTo(.5f).Within(.001f));

            player.transform.position = battery.transform.position + Vector3.right * 2f;
            update.Invoke(battery, null);
            Assert.That(beam.activeSelf, Is.False);

            typeof(KeyPickup).GetField("_collected", Private).SetValue(battery, true);
            player.transform.position = battery.transform.position + Vector3.right * 20f;
            update.Invoke(battery, null);
            Assert.That(beam.activeSelf, Is.False);
        }
        finally
        {
            playerInstance.SetValue(null, originalPlayer);
            objectiveInstance.SetValue(null, originalObjective);
            Object.DestroyImmediate(battery.gameObject);
        }
    }

    private static float Opacity(GameObject beam) => beam.GetComponent<MeshRenderer>().sharedMaterial.GetFloat("_Opacity");

    private void Set(string field, object value) => typeof(GuideArrow).GetField(field, Private).SetValue(_arrow, value);
    private GameObject Make(string name)
    {
        var go = new GameObject(name);
        SceneManager.MoveGameObjectToScene(go, _scene);
        return go;
    }
    private GameObject Beacon() => _scene.GetRootGameObjects().SingleOrDefault(g => g.name == "Guide objective beacon");
}
