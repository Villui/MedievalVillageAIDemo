using UnityEngine;
using UnityEngine.UIElements;

// PlayerController routes Escape here before it processes movement or combat.
[RequireComponent(typeof(UIDocument))]
public sealed class PauseMenu : MonoBehaviour
{
    VisualElement overlay, main, settings;
    Button resume, settingsButton;
    SliderInt master, music, sfx;
    float previousTimeScale;
    bool paused, volumeChanged;
    int resumedFrame = -1;

    void Start() => Bind(GetComponent<UIDocument>().rootVisualElement);

    void Bind(VisualElement root)
    {
        root.pickingMode = PickingMode.Ignore;
        overlay = root.Q("pause-overlay");
        main = root.Q("main");
        settings = root.Q("settings");
        resume = root.Q<Button>("resume");
        settingsButton = root.Q<Button>("open-settings");

        resume.clicked += Resume;
        settingsButton.clicked += ShowSettings;
        root.Q<Button>("back").clicked += ShowMain;
        root.Q<Button>("quit").clicked += Quit;
        master = BindSlider("master", GameAudio.Master);
        music = BindSlider("music", GameAudio.Music);
        sfx = BindSlider("sfx", GameAudio.Sfx);
        overlay.style.display = DisplayStyle.None;
    }

    SliderInt BindSlider(string name, string channel)
    {
        var slider = settings.Q<SliderInt>(name);
        var percent = settings.Q<Label>(name + "-value");
        slider.RegisterValueChangedCallback(change =>
        {
            percent.text = change.newValue + "%";
            GameAudio.SetVolume(channel, change.newValue / 100f);
            volumeChanged = true;
        });
        return slider;
    }

    void ReadVolume(SliderInt slider, string channel)
    {
        int value = Mathf.Clamp(Mathf.RoundToInt(GameAudio.GetVolume(channel) * 100), 0, 100);
        slider.SetValueWithoutNotify(value);
        settings.Q<Label>(slider.name + "-value").text = value + "%";
    }

    internal bool BlocksInput => paused || resumedFrame == Time.frameCount;

    internal bool HandleInput(bool escape)
    {
        // A click on Resume must not also swing a weapon or select an item.
        if (resumedFrame == Time.frameCount) return true;
        if (!escape) return paused;
        if (overlay == null) return false;
        if (paused) Resume();
        else
        {
            previousTimeScale = Time.timeScale;
            Time.timeScale = 0;
            paused = true;
            overlay.style.display = DisplayStyle.Flex;
            ShowMain();
        }
        return true;
    }

    void ShowMain()
    {
        SaveVolume();
        settings.style.display = DisplayStyle.None;
        main.style.display = DisplayStyle.Flex;
        resume.Focus();
    }

    void ShowSettings()
    {
        ReadVolume(master, GameAudio.Master);
        ReadVolume(music, GameAudio.Music);
        ReadVolume(sfx, GameAudio.Sfx);
        main.style.display = DisplayStyle.None;
        settings.style.display = DisplayStyle.Flex;
        master.Focus();
    }

    void SaveVolume()
    {
        if (!volumeChanged) return;
        PlayerPrefs.Save();
        volumeChanged = false;
    }

    internal void Resume()
    {
        if (!paused) return;
        paused = false;
        resumedFrame = Time.frameCount;
        Time.timeScale = previousTimeScale;
        overlay.style.display = DisplayStyle.None;
        SaveVolume();
    }

    void OnDisable() => Resume();

    void Quit()
    {
        SaveVolume();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}

