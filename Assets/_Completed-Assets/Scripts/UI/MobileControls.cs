using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Complete
{
    // On-screen controls for two players sharing one phone held in portrait.
    // Player 1 sits at the bottom (charging port) end, player 2 at the top (front camera) end,
    // so player 2's controls are the same layout rotated by 180 degrees.
    //
    // Touches are read directly (no EventSystem) so that all four controls can be held at once.
    // It runs before the tank scripts so they always see this frame's input.
    [DefaultExecutionOrder(-100)]
    public class MobileControls : MonoBehaviour
    {
        private const int k_PlayerCount = 2;
        private const int k_NoPointer = int.MinValue;
        private const int k_MousePointer = -1;

        // All sizes are fractions of the screen's shorter side.
        private const float k_StickRadius = 0.15f;
        private const float k_KnobRadius = 0.07f;
        private const float k_FireRadius = 0.115f;
        private const float k_Margin = 0.06f;

        private const float k_StickGrabScale = 1.6f;    // How far outside the stick a thumb can land and still grab it.
        private const float k_FireGrabScale = 1.5f;     // Same, for the fire button.
        private const float k_DeadZone = 0.2f;          // Ignores a thumb that is only resting on the stick.


        private class PlayerPad
        {
            public int stickPointer = k_NoPointer;
            public int firePointer = k_NoPointer;

            public Vector2 stickCentre;                 // Screen pixels.
            public Vector2 fireCentre;                  // Screen pixels.
            public Vector2 stick;                       // Direction on the physical screen, length 0 to 1.

            public bool fireHeld;
            public bool fireDown;
            public bool fireUp;

            public RectTransform stickRect;
            public RectTransform knobRect;
            public RectTransform fireRect;
            public Image fireImage;
            public Text fireLabel;
            public Color colour;
        }


        private struct Pointer
        {
            public int id;
            public Vector2 position;
            public bool began;
            public bool ended;
        }


        private static MobileControls s_Instance;

        private readonly PlayerPad[] m_Pads = new PlayerPad[k_PlayerCount];
        private readonly List<Pointer> m_Pointers = new List<Pointer>(10);
        private Sprite m_DiscSprite;
        private Camera m_GameCamera;
        private Vector2Int m_LaidOutSize;
        private Rect m_LaidOutSafeArea;


        // The direction across the ground that matches where the stick points on screen. Its length
        // (0 to 1) is how far the stick is pushed. Zero when the player isn't using the stick.
        public static Vector3 GetSteer(int playerNumber)
        {
            PlayerPad pad = GetPad(playerNumber);

            if (pad == null || pad.stick == Vector2.zero)
                return Vector3.zero;

            Transform view = s_Instance.m_GameCamera.transform;
            Vector3 right = Vector3.ProjectOnPlane(view.right, Vector3.up).normalized;
            Vector3 away = Vector3.ProjectOnPlane(view.forward, Vector3.up).normalized;

            // The camera looks down at an angle, so ground distances up the screen look shorter than they are.
            // Undoing that keeps diagonal movement at the same angle on screen as the stick.
            float foreshortening = Mathf.Max(Mathf.Abs(view.forward.y), 0.1f);
            Vector3 ground = right * pad.stick.x + away * (pad.stick.y / foreshortening);

            return ground.normalized * pad.stick.magnitude;
        }


        public static bool GetFire(int playerNumber)
        {
            PlayerPad pad = GetPad(playerNumber);
            return pad != null && pad.fireHeld;
        }


        public static bool GetFireDown(int playerNumber)
        {
            PlayerPad pad = GetPad(playerNumber);
            return pad != null && pad.fireDown;
        }


        public static bool GetFireUp(int playerNumber)
        {
            PlayerPad pad = GetPad(playerNumber);
            return pad != null && pad.fireUp;
        }


        private static PlayerPad GetPad(int playerNumber)
        {
            if (s_Instance == null || playerNumber < 1 || playerNumber > k_PlayerCount)
                return null;

            return s_Instance.m_Pads[playerNumber - 1];
        }


        public static MobileControls Create(Camera gameCamera, Color playerOneColour, Color playerTwoColour)
        {
            MobileControls controls = new GameObject("MobileControls").AddComponent<MobileControls>();
            controls.m_GameCamera = gameCamera;
            controls.Build(new[] { playerOneColour, playerTwoColour });
            return controls;
        }


        private void Build(Color[] colours)
        {
            s_Instance = this;
            m_DiscSprite = CreateDiscSprite(256);

            Canvas canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            for (int i = 0; i < k_PlayerCount; i++)
            {
                PlayerPad pad = new PlayerPad { colour = colours[i] };
                string prefix = "P" + (i + 1) + " ";

                pad.stickRect = CreateDisc(prefix + "Stick", transform, WithAlpha(Color.black, 0.3f)).rectTransform;
                pad.knobRect = CreateDisc(prefix + "Knob", transform, WithAlpha(pad.colour, 0.85f)).rectTransform;
                pad.fireImage = CreateDisc(prefix + "Fire", transform, WithAlpha(pad.colour, 0.6f));
                pad.fireRect = pad.fireImage.rectTransform;

                Text label = new GameObject("Label", typeof(RectTransform)).AddComponent<Text>();
                label.transform.SetParent(pad.fireRect, false);
                label.rectTransform.anchorMin = Vector2.zero;
                label.rectTransform.anchorMax = Vector2.one;
                label.rectTransform.sizeDelta = Vector2.zero;
                label.font = font;
                label.fontStyle = FontStyle.Bold;
                label.alignment = TextAnchor.MiddleCenter;
                label.color = Color.white;
                label.raycastTarget = false;
                label.text = "FIRE";
                pad.fireLabel = label;

                m_Pads[i] = pad;
            }

            Layout();
        }


        private void OnDestroy()
        {
            if (s_Instance == this)
                s_Instance = null;
        }


        private void Update()
        {
            if (m_LaidOutSize.x != Screen.width || m_LaidOutSize.y != Screen.height || m_LaidOutSafeArea != Screen.safeArea)
                Layout();

            ReadPointers();

            float unit = Mathf.Min(Screen.width, Screen.height);

            for (int i = 0; i < k_PlayerCount; i++)
            {
                // No flip for player 2: both players point at places on the same physical screen.
                UpdateStick(m_Pads[i], unit);
                UpdateFire(m_Pads[i], unit);
            }
        }


        private void ReadPointers()
        {
            m_Pointers.Clear();

            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);
                m_Pointers.Add(new Pointer
                {
                    id = touch.fingerId,
                    position = touch.position,
                    began = touch.phase == TouchPhase.Began,
                    ended = touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled
                });
            }

            // Lets the controls be tried with a mouse in the Editor.
            if (!Application.isMobilePlatform && Input.touchCount == 0 &&
                (Input.GetMouseButton(0) || Input.GetMouseButtonDown(0)))
            {
                m_Pointers.Add(new Pointer
                {
                    id = k_MousePointer,
                    position = Input.mousePosition,
                    began = Input.GetMouseButtonDown(0)
                });
            }
        }


        private void UpdateStick(PlayerPad pad, float unit)
        {
            float radius = unit * k_StickRadius;
            Pointer pointer;

            if (!TryFollow(ref pad.stickPointer, out pointer))
                TryClaim(ref pad.stickPointer, pad.stickCentre, radius * k_StickGrabScale, out pointer);

            Vector2 offset = Vector2.zero;

            if (pad.stickPointer != k_NoPointer)
                offset = Vector2.ClampMagnitude(pointer.position - pad.stickCentre, radius);

            pad.knobRect.anchoredPosition = pad.stickCentre + offset;

            Vector2 deflection = offset / radius;
            pad.stick = deflection.magnitude < k_DeadZone ? Vector2.zero : deflection;
        }


        private void UpdateFire(PlayerPad pad, float unit)
        {
            Pointer pointer;
            bool wasHeld = pad.fireHeld;

            if (!TryFollow(ref pad.firePointer, out pointer))
                TryClaim(ref pad.firePointer, pad.fireCentre, unit * k_FireRadius * k_FireGrabScale, out pointer);

            pad.fireHeld = pad.firePointer != k_NoPointer;
            pad.fireDown = pad.fireHeld && !wasHeld;
            pad.fireUp = !pad.fireHeld && wasHeld;

            pad.fireImage.color = WithAlpha(pad.colour, pad.fireHeld ? 0.95f : 0.6f);
            pad.fireRect.localScale = Vector3.one * (pad.fireHeld ? 0.92f : 1f);
        }


        // Keeps tracking the finger that already owns a control. Releases the control once that finger lifts.
        private bool TryFollow(ref int ownedId, out Pointer pointer)
        {
            pointer = default(Pointer);

            if (ownedId == k_NoPointer)
                return false;

            for (int i = 0; i < m_Pointers.Count; i++)
            {
                if (m_Pointers[i].id == ownedId && !m_Pointers[i].ended)
                {
                    pointer = m_Pointers[i];
                    return true;
                }
            }

            ownedId = k_NoPointer;
            return false;
        }


        private void TryClaim(ref int ownedId, Vector2 centre, float grabRadius, out Pointer pointer)
        {
            pointer = default(Pointer);

            for (int i = 0; i < m_Pointers.Count; i++)
            {
                if (m_Pointers[i].began && (m_Pointers[i].position - centre).sqrMagnitude <= grabRadius * grabRadius)
                {
                    pointer = m_Pointers[i];
                    ownedId = pointer.id;
                    return;
                }
            }
        }


        private void Layout()
        {
            m_LaidOutSize = new Vector2Int(Screen.width, Screen.height);
            m_LaidOutSafeArea = Screen.safeArea;

            float width = Screen.width;
            float height = Screen.height;
            float unit = Mathf.Min(width, height);
            float margin = unit * k_Margin;
            float stickRadius = unit * k_StickRadius;
            float fireRadius = unit * k_FireRadius;
            Rect safe = m_LaidOutSafeArea;

            for (int i = 0; i < k_PlayerCount; i++)
            {
                PlayerPad pad = m_Pads[i];
                bool flipped = i == 1;

                // Safe area insets (notch, rounded corners) as this player sees them.
                float left = flipped ? width - safe.xMax : safe.xMin;
                float right = flipped ? safe.xMin : width - safe.xMax;
                float bottom = flipped ? height - safe.yMax : safe.yMin;

                float rowY = bottom + margin + stickRadius;
                Vector2 stick = new Vector2(left + margin + stickRadius, rowY);
                Vector2 fire = new Vector2(width - right - margin - fireRadius, rowY);

                if (flipped)
                {
                    Vector2 size = new Vector2(width, height);
                    stick = size - stick;
                    fire = size - fire;
                }

                pad.stickCentre = stick;
                pad.fireCentre = fire;

                Place(pad.stickRect, stick, stickRadius, flipped);
                Place(pad.knobRect, stick, unit * k_KnobRadius, flipped);
                Place(pad.fireRect, fire, fireRadius, flipped);
                pad.fireLabel.fontSize = Mathf.RoundToInt(fireRadius * 0.45f);
            }
        }


        private static void Place(RectTransform rect, Vector2 centre, float radius, bool flipped)
        {
            rect.anchoredPosition = centre;
            rect.sizeDelta = Vector2.one * radius * 2f;
            rect.localRotation = Quaternion.Euler(0f, 0f, flipped ? 180f : 0f);
        }


        private Image CreateDisc(string name, Transform parent, Color colour)
        {
            Image image = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
            image.transform.SetParent(parent, false);
            image.rectTransform.anchorMin = Vector2.zero;
            image.rectTransform.anchorMax = Vector2.zero;
            image.sprite = m_DiscSprite;
            image.color = colour;
            image.raycastTarget = false;
            return image;
        }


        private static Color WithAlpha(Color colour, float alpha)
        {
            colour.a = alpha;
            return colour;
        }


        // A white anti-aliased circle with a brighter rim, so no art assets are needed.
        private static Sprite CreateDiscSprite(int size)
        {
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;

            Color32[] pixels = new Color32[size * size];
            float radius = size * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - radius;
                    float dy = y + 0.5f - radius;
                    float distance = Mathf.Sqrt(dx * dx + dy * dy);

                    float coverage = Mathf.Clamp01(radius - distance);
                    float alpha = distance > radius * 0.92f ? 1f : 0.75f;

                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(coverage * alpha * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();

            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }
    }
}
