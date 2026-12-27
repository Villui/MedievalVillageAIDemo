using UnityEngine;
using UnityEngine.UIElements;

// Shows an area name for a few seconds. The look is in Assets/UI/AreaTitle.
[RequireComponent(typeof(UIDocument))]
public sealed class AreaTitle : MonoBehaviour
{
    [SerializeField, Min(0)] float secondsOnScreen = 4f;

    Label town, island, wilderness, current;

    // Lay out all three names with the panel's actual font at startup. The
    // invisible labels stay in the layout, so zone changes only toggle fades.
    public void Prepare(string townName, string islandName, string wildernessName)
    {
        var original = GetComponent<UIDocument>().rootVisualElement.Q<Label>("area-name");
        if (town != original)
        {
            town = original;
            island = AddTitle(town.parent);
            wilderness = AddTitle(town.parent);
        }
        town.text = townName;
        island.text = islandName;
        wilderness.text = wildernessName;
    }

    static Label AddTitle(VisualElement parent)
    {
        // Each row overlaps the original, centered by the same layout rules.
        var row = new VisualElement { pickingMode = PickingMode.Ignore };
        row.AddToClassList("screen");
        var title = new Label { pickingMode = PickingMode.Ignore };
        title.AddToClassList("area-name");
        row.Add(title);
        parent.Add(row);
        return title;
    }

    public void Show(string areaName)
    {
        var next = town?.text == areaName ? town :
                   island?.text == areaName ? island :
                   wilderness?.text == areaName ? wilderness : null;
        if (next == null)
        {
            next = GetComponent<UIDocument>().rootVisualElement.Q<Label>("area-name");
            next.text = areaName;
        }

        CancelInvoke();
        if (current != null && current != next)
        {
            // A rapid return across a border must not overlap two fading names.
            current.style.visibility = Visibility.Hidden;
            FadeOut();
        }
        current = next;
        current.style.visibility = StyleKeyword.Null;
        FadeOut();
        Invoke(nameof(FadeIn), .05f);
        Invoke(nameof(FadeOut), secondsOnScreen);
    }

    void FadeIn() => current.AddToClassList("visible");
    void FadeOut() => current.RemoveFromClassList("visible");
}
