using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Canvas))]
public class GameClockDisplay : MonoBehaviour
{
    [SerializeField] TMP_FontAsset font;
    [SerializeField] Sprite boxSprite;
    [SerializeField] Vector2 boxSize = new Vector2(150f, 36f);
    [SerializeField] Vector2 screenMargin = new Vector2(8f, 8f);
    [SerializeField] Vector2 textPadding = new Vector2(8f, 4f);
    [SerializeField] float fontSize = 28f;

    private TMP_Text clockText;
    private GameClock subscribedClock;

    private void Awake()
    {
        if (font == null)
            throw new InvalidOperationException($"GameClockDisplay on '{gameObject.name}' has no font; assign the dialog font (Orange kid SDF).");
        if (boxSprite == null)
            throw new InvalidOperationException($"GameClockDisplay on '{gameObject.name}' has no box sprite; assign Art/gfx/dialog-plain.");

        RectTransform box = BuildBox();
        clockText = BuildText(box);
    }

    private void Start()
    {
        subscribedClock = GameClock.Instance;
        subscribedClock.OnGameMinutePassed += Show;
        Show(subscribedClock.Now);
    }

    private void OnDestroy()
    {
        if (subscribedClock is not null) subscribedClock.OnGameMinutePassed -= Show;
    }

    private void Show(GameTimestamp now)
    {
        clockText.text = now.ToMinutePrecisionString();
    }

    private RectTransform BuildBox()
    {
        var boxObject = new GameObject("GameClockBox", typeof(RectTransform), typeof(Image));
        var box = (RectTransform)boxObject.transform;
        box.SetParent(transform, false);
        box.anchorMin = Vector2.one;
        box.anchorMax = Vector2.one;
        box.pivot = Vector2.one;
        box.anchoredPosition = -screenMargin;
        box.sizeDelta = boxSize;

        var background = boxObject.GetComponent<Image>();
        background.sprite = boxSprite;
        background.type = Image.Type.Sliced;
        background.color = Color.white;
        background.raycastTarget = false;
        return box;
    }

    private TMP_Text BuildText(RectTransform box)
    {
        var textObject = new GameObject("GameClockText", typeof(RectTransform), typeof(TextMeshProUGUI));
        var area = (RectTransform)textObject.transform;
        area.SetParent(box, false);
        area.anchorMin = Vector2.zero;
        area.anchorMax = Vector2.one;
        area.offsetMin = textPadding;
        area.offsetMax = -textPadding;

        var text = textObject.GetComponent<TextMeshProUGUI>();
        text.font = font;
        text.color = Color.black;
        text.alignment = TextAlignmentOptions.Center;
        text.enableAutoSizing = true;
        text.fontSizeMin = 8f;
        text.fontSizeMax = fontSize;
        text.raycastTarget = false;
        return text;
    }
}
