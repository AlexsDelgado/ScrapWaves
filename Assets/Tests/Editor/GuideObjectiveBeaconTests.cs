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

    private void Set(string field, object value) => typeof(GuideArrow).GetField(field, Private).SetValue(_arrow, value);
    private GameObject Make(string name)
    {
        var go = new GameObject(name);
        SceneManager.MoveGameObjectToScene(go, _scene);
        return go;
    }
    private GameObject Beacon() => _scene.GetRootGameObjects().SingleOrDefault(g => g.name == "Guide objective beacon");
}
