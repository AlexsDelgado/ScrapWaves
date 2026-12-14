using UnityEngine;
#if UNITY_EDITOR
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
#endif

/// <summary>Editor-only gameplay QA protection. Numpad 0 toggles it for the current run.</summary>
[DisallowMultipleComponent]
public class DebugInfiniteHealth : MonoBehaviour
{
    [SerializeField, Tooltip("Leave empty to find the player in this scene.")]
    private PlayerHealth _playerHealth;

    [SerializeField, Tooltip("Start with QA damage immunity enabled.")]
    private bool _startEnabled;

    [SerializeField, Tooltip("Show an overlay while QA damage immunity is enabled.")]
    private bool _showOverlay = true;

#if UNITY_EDITOR
    private bool _active;

    // Release checklist: remove this bootstrap after Advancement 9 QA.
    // Keep the scene objects inactive in the asset, so no scene change enables the tools for players.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterGameplayTools()
    {
        SceneManager.sceneLoaded -= EnableGameplayTools;
        SceneManager.sceneLoaded += EnableGameplayTools;
    }

    private static void EnableGameplayTools(Scene scene, LoadSceneMode mode)
    {
        if (scene.path != "Assets/Scenes/GameplayScene.unity")
            return;

        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if ((root.name == "DEBUG_InfiniteHealth" && root.TryGetComponent<DebugInfiniteHealth>(out _)) ||
                (root.name == "DEBUGTESTINVENTORY" && root.TryGetComponent<DebugCrafting>(out _)))
                root.SetActive(true);
        }
    }

    private void OnEnable()
    {
        _active = _startEnabled;
        SyncPlayer();
    }

    private void Update()
    {
        if (Keyboard.current != null && Keyboard.current.numpad0Key.wasPressedThisFrame)
        {
            _active = !_active;
            SyncPlayer();
            Debug.Log($"[DebugInfiniteHealth] Damage immunity: {(_active ? "ON" : "OFF")}", this);
        }
        else if (_active && _playerHealth == null)
        {
            SyncPlayer();
        }
    }

    private void OnDisable()
    {
        if (_playerHealth != null)
            _playerHealth.SetDebugDamageImmunity(false);
    }

    private void SyncPlayer()
    {
        if (_playerHealth == null || _playerHealth.gameObject.scene != gameObject.scene)
        {
            _playerHealth = null;
            foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            {
                _playerHealth = root.GetComponentInChildren<PlayerHealth>(true);
                if (_playerHealth != null)
                    break;
            }
        }

        if (_playerHealth != null)
            _playerHealth.SetDebugDamageImmunity(_active);
    }

    private void OnGUI()
    {
        if (!_active || !_showOverlay)
            return;

        var style = new GUIStyle(GUI.skin.box)
        {
            fontSize = 16,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            normal = { textColor = Color.cyan }
        };

        const float width = 280f;
        const float height = 34f;
        GUI.Box(new Rect((Screen.width - width) * 0.5f, Screen.height - height - 12f, width, height),
            "QA DAMAGE IMMUNITY (Numpad 0)", style);
    }
#endif
}
