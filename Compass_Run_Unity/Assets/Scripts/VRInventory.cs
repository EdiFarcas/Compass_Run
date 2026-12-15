using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using CompassRun.Hands;
using CompassRun.Inventory;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public class VRInventory : MonoBehaviour
{
    [Serializable]
    public struct ItemDisplayOverride
    {
        [Tooltip("Numele GameObject-ului (sau o parte din el, ex: Spray_Ursi, Busola).")]
        public string objectNameMatch;

        [Tooltip("Numele scurt afișat în caseta pătrată (ex: Spray, Busolă).")]
        public string shortName;

        [Tooltip("Tipul iconiței vectoriale implicite.")]
        public InventoryItemIconType iconType;

        [Tooltip("Opțional: sprite custom pentru iconiță (suprascrie iconType).")]
        public Sprite customIcon;

        [Tooltip("Culoarea iconiței în hotbar.")]
        public Color iconTint;
    }

    private sealed class InventorySlotEntry
    {
        public XRGrabInteractable item;
        public bool isStored;
        public float equippedTimestamp;
    }

    [Header("Referințe")]
    public XRBaseInteractor rightHandInteractor;
    public XRBaseInteractor leftHandInteractor;
    public TMP_Text inventoryText; // Păstrat pentru compatibilitate; ascuns automat când e activ hotbar-ul stil Roblox

    [Header("Hotbar UI (Stil Roblox + Forest Glassmorphism)")]
    [Tooltip("Activează bara de inventar cu casete pătrate, iconițe și nume scurte (stil Roblox).")]
    public bool useRobloxHotbarUI = true;

    [Tooltip("Opțional: referință către InventoryHotbarUI din scenă. Dacă este goală, se creează automat la Start.")]
    public InventoryHotbarUI hotbarUI;

    [Range(1, 9)]
    [Tooltip("Numărul minim de casete pătrate afișate în bara de inventar.")]
    public int slotCount = 5;

    [Tooltip("Afișează linia discretă de taste sub bara de inventar.")]
    public bool showControlHints = true;

    [Tooltip("Permite selectarea directă a sloturilor cu tastele 1-9 (ca în Roblox).")]
    public bool enableNumberKeyShortcuts = false;

    [Tooltip("Suprascrieri opționale de nume scurt, iconiță și culoare pentru obiecte.")]
    public List<ItemDisplayOverride> itemDisplayOverrides = new List<ItemDisplayOverride>();

    [Header("Obiecte puse automat în inventar la Start")]
    public List<XRGrabInteractable> startingItems = new List<XRGrabInteractable>();

    [Header("Taste (Input Actions)")]
    public InputActionProperty storeAction;    // Bagă obiectul din mână în inventar (ex: I)
    public InputActionProperty equipAction;    // Scoate obiectul selectat în mână (ex: E)
    public InputActionProperty nextItemAction; // Mută selecția la următorul obiect (ex: Tab sau N)

    private sealed class EquippedGrip
    {
        public XRBaseInteractor hand;
        public XRGrabInteractable item;
        public bool gripPressed;
    }
    private readonly List<EquippedGrip> equippedGrips = new List<EquippedGrip>();

    private static void ReleaseFromHand(IXRSelectInteractor hand, XRGrabInteractable item)
    {
        if (hand is XRBaseInteractor input && input.isPerformingManualInteraction)
            input.EndManualInteraction();
        else if (item.interactionManager)
            item.interactionManager.SelectExit(hand, item);
    }

    private void UpdateEquippedGrips()
    {
        for (int i = equippedGrips.Count - 1; i >= 0; i--)
        {
            var grip = equippedGrips[i];
            if (!grip.hand || !grip.item || !grip.hand.isPerformingManualInteraction)
            { equippedGrips.RemoveAt(i); continue; }
            // Equipped items stay in hand until the player takes over with a physical grip.
            // Holding and releasing grip then drops normally, exactly like a direct pickup.
            if (grip.hand is XRBaseInputInteractor input)
            {
                bool pressed = input.selectInput.ReadIsPerformed();
                if (pressed) grip.gripPressed = true;
                else if (grip.gripPressed)
                {
                    grip.hand.EndManualInteraction();
                    equippedGrips.RemoveAt(i);
                }
            }
        }
    }

    private const int MaxSlots = 9;
    private readonly List<InventorySlotEntry> slots = new List<InventorySlotEntry>();
    private readonly List<InventorySlotDisplayData> displayBuffer = new List<InventorySlotDisplayData>();
    private int selectedIndex = 0;
    private int lastHintSlotCount = -1;
    private bool createdHotbarAtRuntime = false;

    private static readonly Key[] NumberKeys =
    {
        Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5,
        Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9
    };

    void Start()
    {
        ResolveInteractorsIfMissing();

        ResetInventory();

        SetupUI();
        UpdateUI(instant: true);
    }

    public int OccupiedCount => CountOccupiedSlots();
    public bool IsStored(XRGrabInteractable item)
    {
        int index = FindSlotIndexOf(item);
        return index >= 0 && slots[index].isStored;
    }

    public void ResetInventory()
    {
        // CourseSession restores these active objects to their original table poses afterwards.
        foreach (var slot in slots)
        {
            if (!slot.item) continue;
            if (slot.item.interactionManager)
                foreach (var hand in slot.item.interactorsSelecting.ToArray())
                    ReleaseFromHand(hand, slot.item);
            slot.item.gameObject.SetActive(true);
        }
        equippedGrips.Clear();
        int initialSlots = Mathf.Clamp(Mathf.Max(slotCount, startingItems.Count), 1, MaxSlots);
        slots.Clear();
        for (int i = 0; i < initialSlots; i++)
            slots.Add(new InventorySlotEntry());

        int writeIndex = 0;
        foreach (var item in startingItems)
        {
            if (item == null || ContainsItem(item))
                continue;

            if (writeIndex >= slots.Count)
            {
                if (slots.Count >= MaxSlots)
                    break;
                slots.Add(new InventorySlotEntry());
            }

            ZeroRigidbodyVelocity(item);
            item.gameObject.SetActive(false);
            slots[writeIndex].item = item;
            slots[writeIndex].isStored = true;
            writeIndex++;
        }

        selectedIndex = FindFirstOccupiedSlotIndex();
        if (selectedIndex < 0)
            selectedIndex = 0;

        UpdateUI(instant: true);
    }

    void OnEnable()
    {
        storeAction.action?.Enable();
        equipAction.action?.Enable();
        nextItemAction.action?.Enable();

        if (storeAction.action != null) storeAction.action.performed += OnStorePressed;
        if (equipAction.action != null) equipAction.action.performed += OnEquipPressed;
        if (nextItemAction.action != null) nextItemAction.action.performed += OnNextPressed;
    }

    void OnDisable()
    {
        if (storeAction.action != null) storeAction.action.performed -= OnStorePressed;
        if (equipAction.action != null) equipAction.action.performed -= OnEquipPressed;
        if (nextItemAction.action != null) nextItemAction.action.performed -= OnNextPressed;
    }

    void Update()
    {
        if (enableNumberKeyShortcuts)
            HandleNumberKeyInput();

        UpdateEquippedGrips();
        SyncDroppedOrMissingItems();
    }

    private void SetupUI()
    {
        if (!useRobloxHotbarUI)
            return;

        // Ascundem vechiul text simplu de inventar (dacă era asignat în scenă) pentru a evita dublarea
        if (inventoryText != null)
        {
            inventoryText.text = string.Empty;
            inventoryText.gameObject.SetActive(false);
        }

        if (hotbarUI == null)
            hotbarUI = FindAnyObjectByType<InventoryHotbarUI>();

        if (hotbarUI == null)
        {
            hotbarUI = InventoryHotbarUI.BuildHotbarHierarchy(slots.Count, showHints: showControlHints);
            createdHotbarAtRuntime = true;
        }

        if (hotbarUI != null)
        {
            hotbarUI.SetClickHandler(HandleSlotClicked);
            hotbarUI.SetShowControlHints(showControlHints);
            lastHintSlotCount = slots.Count;
            hotbarUI.SetHintText(BuildControlHintText());
        }
    }

    void OnDestroy()
    {
        if (createdHotbarAtRuntime && hotbarUI != null)
            Destroy(hotbarUI.gameObject);
    }

    private void HandleNumberKeyInput()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null)
            return;

        int maxCheck = Mathf.Min(slots.Count, NumberKeys.Length);
        for (int i = 0; i < maxCheck; i++)
        {
            if (kb[NumberKeys[i]].wasPressedThisFrame)
            {
                SelectSlot(i);
                break;
            }
        }
    }

    private void HandleSlotClicked(int index)
    {
        if (index < 0 || index >= slots.Count)
            return;

        if (selectedIndex == index && slots[index].item != null && slots[index].isStored)
        {
            TryEquipSelectedSlot();
            return;
        }

        SelectSlot(index);
    }

    public void SelectSlot(int index)
    {
        if (slots.Count == 0)
            return;

        int clamped = Mathf.Clamp(index, 0, slots.Count - 1);
        if (clamped == selectedIndex)
            return;

        selectedIndex = clamped;
        UpdateUI();
    }

    private void OnNextPressed(InputAction.CallbackContext ctx)
    {
        if (!ctx.ReadValueAsButton()) return;
        if (slots.Count == 0)
            return;

        // Dacă există obiecte în inventar, sărim direct la următorul slot ocupat (rapid și ergonomic)
        int occupiedCount = CountOccupiedSlots();
        if (occupiedCount > 0)
        {
            for (int offset = 1; offset <= slots.Count; offset++)
            {
                int candidate = (selectedIndex + offset) % slots.Count;
                if (slots[candidate].item != null)
                {
                    selectedIndex = candidate;
                    UpdateUI();
                    return;
                }
            }
        }

        selectedIndex = (selectedIndex + 1) % slots.Count;
        UpdateUI();
    }

    private void OnStorePressed(InputAction.CallbackContext ctx)
    {
        if (ctx.ReadValueAsButton()) TryStoreHeldItem();
    }

    public bool TryStoreHeldItem()
    {
        ResolveInteractorsIfMissing();

        XRBaseInteractor activeHand = null;
        if (rightHandInteractor != null && rightHandInteractor.hasSelection)
            activeHand = rightHandInteractor;
        else if (leftHandInteractor != null && leftHandInteractor.hasSelection)
            activeHand = leftHandInteractor;

        if (activeHand == null)
            return false;

        var held = activeHand.firstInteractableSelected as XRGrabInteractable;
        if (held == null)
            return false;

        if (FindSlotIndexOf(held) < 0 && FindFirstEmptySlotIndex() < 0 && slots.Count >= MaxSlots)
            return false;

        ReleaseFromHand(activeHand, held);
        equippedGrips.RemoveAll(grip => grip.item == held);
        foreach (var audio in held.GetComponentsInChildren<AudioSource>()) audio.Stop();
        foreach (var particles in held.GetComponentsInChildren<ParticleSystem>())
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ZeroRigidbodyVelocity(held);
        held.gameObject.SetActive(false);

        int existingIdx = FindSlotIndexOf(held);
        if (existingIdx >= 0)
        {
            slots[existingIdx].isStored = true;
            selectedIndex = existingIdx;
        }
        else
        {
            int targetIdx = FindFirstEmptySlotIndex();
            if (targetIdx < 0)
            {
                if (slots.Count < MaxSlots)
                {
                    slots.Add(new InventorySlotEntry());
                    targetIdx = slots.Count - 1;
                }
                else
                {
                    // Inventar complet plin (9/9): reactivăm obiectul ca să nu dispară
                    held.gameObject.SetActive(true);
                    return false;
                }
            }

            slots[targetIdx].item = held;
            slots[targetIdx].isStored = true;
            selectedIndex = targetIdx;
        }

        UpdateUI();
        return true;
    }

    private void OnEquipPressed(InputAction.CallbackContext ctx)
    {
        if (ctx.ReadValueAsButton()) TryEquipSelectedSlot();
    }

    public bool TryEquipSelectedSlot()
    {
        if (slots.Count == 0)
            return false;

        ResolveInteractorsIfMissing();

        selectedIndex = Mathf.Clamp(selectedIndex, 0, slots.Count - 1);
        InventorySlotEntry entry = slots[selectedIndex];

        if (entry.item == null || !entry.isStored)
            return false;

        XRBaseInteractor freeHand = null;
        if (rightHandInteractor != null && !rightHandInteractor.hasSelection)
            freeHand = rightHandInteractor;
        else if (leftHandInteractor != null && !leftHandInteractor.hasSelection)
            freeHand = leftHandInteractor;

        if (freeHand == null || !freeHand.isActiveAndEnabled || !freeHand.interactionManager)
            return false;

        XRGrabInteractable item = entry.item;
        XRHandHoldPose holdPose = item.GetComponent<XRHandHoldPose>();
        if (holdPose != null)
            holdPose.PrepareForInteractor(freeHand);

        Transform attachTarget = freeHand.GetAttachTransform(item) != null
            ? freeHand.GetAttachTransform(item)
            : freeHand.transform;

        Transform itemAttach = item.attachTransform;
        if (itemAttach != null && itemAttach != item.transform)
        {
            // Pre-align the item's attachTransform with the hand attach so StartManualInteraction snaps with zero jump
            Quaternion targetRot = attachTarget.rotation * Quaternion.Inverse(itemAttach.localRotation);
            Vector3 targetPos = attachTarget.position - targetRot * Vector3.Scale(itemAttach.localPosition, item.transform.lossyScale);
            item.transform.SetPositionAndRotation(targetPos, targetRot);
        }
        else
        {
            item.transform.SetPositionAndRotation(attachTarget.position, attachTarget.rotation);
        }
        ZeroRigidbodyVelocity(item);
        item.gameObject.SetActive(true);

        if (freeHand.interactionManager != null)
            freeHand.StartManualInteraction((IXRSelectInteractable)item);

        if (!item.interactorsSelecting.Contains(freeHand))
        {
            item.gameObject.SetActive(false);
            return false;
        }

        // Păstrăm obiectul în caseta sa pătrată (stil Roblox) marcat ca "în mână"
        equippedGrips.Add(new EquippedGrip { hand = freeHand, item = item });
        entry.isStored = false;
        entry.equippedTimestamp = Time.unscaledTime;
        UpdateUI();
        return true;
    }

    /// <summary>
    /// Dacă jucătorul lasă din mână (aruncă/pune pe jos) un obiect scos din inventar,
    /// eliberăm automat caseta corespunzătoare și actualizăm hotbar-ul.
    /// </summary>
    private void SyncDroppedOrMissingItems()
    {
        bool changed = false;

        for (int i = 0; i < slots.Count; i++)
        {
            InventorySlotEntry entry = slots[i];
            if (entry.item == null)
                continue;

            if (!entry.isStored &&
                Time.unscaledTime - entry.equippedTimestamp > 0.15f &&
                !IsHeldByAnyHand(entry.item))
            {
                entry.item = null;
                entry.isStored = false;
                changed = true;
            }
        }

        if (changed)
            UpdateUI();
    }

    private bool IsHeldByAnyHand(XRGrabInteractable item)
    {
        if (item == null)
            return false;

        if (rightHandInteractor != null && rightHandInteractor.hasSelection &&
            ReferenceEquals(rightHandInteractor.firstInteractableSelected, item))
            return true;

        if (leftHandInteractor != null && leftHandInteractor.hasSelection &&
            ReferenceEquals(leftHandInteractor.firstInteractableSelected, item))
            return true;

        return item.interactorsSelecting.Any(interactor => !(interactor is XRSocketInteractor));
    }

    private void UpdateUI(bool instant = false)
    {
        if (useRobloxHotbarUI && hotbarUI != null)
        {
            displayBuffer.Clear();
            for (int i = 0; i < slots.Count; i++)
            {
                InventorySlotEntry entry = slots[i];
                bool occupied = entry.item != null;

                string shortName = string.Empty;
                InventoryItemIconType iconType = InventoryItemIconType.Generic;
                Sprite customIcon = null;
                Color iconTint = Color.white;

                if (occupied)
                    ResolveItemPresentation(entry.item.gameObject, out shortName, out iconType, out customIcon, out iconTint);

                displayBuffer.Add(new InventorySlotDisplayData
                {
                    IsOccupied = occupied,
                    IsSelected = i == selectedIndex,
                    IsEquippedInHand = occupied && !entry.isStored,
                    ShortName = shortName,
                    IconType = iconType,
                    CustomIcon = customIcon,
                    IconTint = iconTint
                });
            }

            if (slots.Count != lastHintSlotCount)
            {
                lastHintSlotCount = slots.Count;
                hotbarUI.SetHintText(BuildControlHintText());
            }

            hotbarUI.RefreshSlots(displayBuffer, instant);
            return;
        }

        // Fallback text legacy (doar dacă useRobloxHotbarUI == false)
        if (inventoryText == null)
            return;

        if (CountOccupiedSlots() == 0)
        {
            inventoryText.text = "Inventar: (gol)";
            return;
        }

        StringBuilder sb = new StringBuilder();
        sb.AppendLine("Inventar:");
        for (int i = 0; i < slots.Count; i++)
        {
            if (slots[i].item == null)
                continue;

            ResolveItemPresentation(slots[i].item.gameObject, out string shortName, out _, out _, out _);
            string suffix = slots[i].isStored ? string.Empty : " [mână]";
            if (i == selectedIndex)
                sb.AppendLine($"> {i + 1}. {shortName}{suffix} <");
            else
                sb.AppendLine($"  {i + 1}. {shortName}{suffix}");
        }

        inventoryText.text = sb.ToString();
    }

    private void ResolveItemPresentation(
        GameObject itemGo,
        out string shortName,
        out InventoryItemIconType iconType,
        out Sprite customIcon,
        out Color iconTint)
    {
        customIcon = null;
        string rawName = itemGo != null ? itemGo.name : string.Empty;

        // 1. Verificăm suprascrierile configurate în Inspector
        for (int i = 0; i < itemDisplayOverrides.Count; i++)
        {
            ItemDisplayOverride ov = itemDisplayOverrides[i];
            if (string.IsNullOrWhiteSpace(ov.objectNameMatch))
                continue;

            if (rawName.IndexOf(ov.objectNameMatch, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                shortName = string.IsNullOrWhiteSpace(ov.shortName) ? FormatShortName(rawName) : ov.shortName.Trim();
                iconType = ov.iconType;
                customIcon = ov.customIcon;
                iconTint = ov.iconTint.a > 0.01f ? ov.iconTint : Color.white;
                return;
            }
        }

        // 2. Mapare curată pentru obiectele din Compass Run (nume scurte + iconițe + culori potrivite cu HUD-ul)
        string lower = rawName.ToLowerInvariant();
        if (lower.Contains("busol") || lower.Contains("compass"))
        {
            shortName = "Busolă";
            iconType = InventoryItemIconType.Compass;
            iconTint = new Color(0.980f, 0.745f, 0.235f, 1f); // Warm Gold-Amber
            return;
        }

        if (lower.Contains("hart") || lower.Contains("map"))
        {
            shortName = "Hartă";
            iconType = InventoryItemIconType.Map;
            iconTint = new Color(0.835f, 0.875f, 0.655f, 1f); // Parchment Sage
            return;
        }

        if (lower.Contains("fluier") || lower.Contains("whistle"))
        {
            shortName = "Fluier";
            iconType = InventoryItemIconType.Whistle;
            iconTint = new Color(0.320f, 0.815f, 0.990f, 1f); // Luminous Cyan
            return;
        }

        if (lower.Contains("spray"))
        {
            shortName = "Spray";
            iconType = InventoryItemIconType.Spray;
            iconTint = new Color(0.985f, 0.545f, 0.220f, 1f); // Bear-Spray Orange
            return;
        }

        if (lower.Contains("waterbottle") || lower.Contains("sticl"))
        {
            shortName = "Apă";
            iconType = InventoryItemIconType.Water;
            iconTint = new Color(.22f, .74f, .97f);
            return;
        }

        if (lower.Contains("inel") || lower.Contains("ring"))
        {
            shortName = "Inel";
            iconType = InventoryItemIconType.Ring;
            iconTint = new Color(0.985f, 0.820f, 0.300f, 1f); // Checkpoint Gold
            return;
        }

        // 3. Fallback curat pentru orice alt obiect adăugat ulterior
        DesktopPickup pickup = itemGo != null ? itemGo.GetComponent<DesktopPickup>() : null;
        string source = pickup != null && !string.IsNullOrWhiteSpace(pickup.displayName)
            ? pickup.displayName
            : rawName;

        shortName = FormatShortName(source);
        iconType = InventoryItemIconType.Generic;
        iconTint = new Color(0.820f, 0.895f, 0.955f, 1f); // Frost Slate
    }

    private static string FormatShortName(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return "Obiect";

        string clean = raw.Replace("(Clone)", string.Empty).Trim();
        int parenIdx = clean.IndexOf('(');
        if (parenIdx > 0)
            clean = clean.Substring(0, parenIdx).Trim();

        string[] tokens = clean.Split(new[] { '_', '-', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        string candidate = tokens.Length > 0 ? tokens[0] : clean;

        if (candidate.Length > 9)
            candidate = candidate.Substring(0, 8) + "…";

        if (candidate.Length > 1)
            candidate = char.ToUpper(candidate[0]) + candidate.Substring(1);
        else if (candidate.Length == 1)
            candidate = candidate.ToUpperInvariant();

        return candidate;
    }

    private string BuildControlHintText()
    {
        string nextKey = GetShortBindingLabel(nextItemAction, "F3");
        string equipKey = GetShortBindingLabel(equipAction, "F1");
        string storeKey = GetShortBindingLabel(storeAction, "F2");

        string selectPart = enableNumberKeyShortcuts
            ? $"1-{slots.Count}/{nextKey} Select"
            : $"{nextKey} Select";

        return $"{selectPart}  •  {equipKey} Scoate  •  {storeKey} Pune  •  F4 Bea";
    }

    private static string GetShortBindingLabel(InputActionProperty prop, string fallback)
    {
        if (prop.action == null || prop.action.bindings.Count == 0)
            return fallback;

        string label = prop.action.GetBindingDisplayString(0, InputBinding.DisplayStringOptions.DontIncludeInteractions);
        if (string.IsNullOrWhiteSpace(label))
            return fallback;

        return label.Length > 8 ? label.Substring(0, 8) : label;
    }

    private void ResolveInteractorsIfMissing()
    {
        if (rightHandInteractor != null && leftHandInteractor != null)
            return;

        XROrigin origin = FindAnyObjectByType<XROrigin>();
        XRBaseInteractor[] all = origin != null
            ? origin.GetComponentsInChildren<XRBaseInteractor>(true)
            : FindObjectsByType<XRBaseInteractor>(FindObjectsInactive.Include);

        foreach (XRBaseInteractor interactor in all)
        {
            if (interactor == null || !interactor.gameObject.activeInHierarchy)
                continue;

            string path = GetHierarchyPath(interactor.transform).ToLowerInvariant();
            if (path.Contains("teleport") || path.Contains("poke") || path.Contains("gaze"))
                continue;

            if (rightHandInteractor == null && path.Contains("right"))
                rightHandInteractor = interactor;
            else if (leftHandInteractor == null && path.Contains("left"))
                leftHandInteractor = interactor;
        }
    }

    private static string GetHierarchyPath(Transform t)
    {
        StringBuilder sb = new StringBuilder(t.name);
        Transform current = t.parent;
        int depth = 0;
        while (current != null && depth < 4)
        {
            sb.Insert(0, current.name + "/");
            current = current.parent;
            depth++;
        }
        return sb.ToString();
    }

    private static void ZeroRigidbodyVelocity(XRGrabInteractable item)
    {
        if (item == null)
            return;

        Rigidbody rb = item.GetComponent<Rigidbody>();
        if (rb != null && !rb.isKinematic)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }
    }

    private bool ContainsItem(XRGrabInteractable item) => FindSlotIndexOf(item) >= 0;

    private int FindSlotIndexOf(XRGrabInteractable item)
    {
        for (int i = 0; i < slots.Count; i++)
        {
            if (slots[i].item == item)
                return i;
        }
        return -1;
    }

    private int FindFirstEmptySlotIndex()
    {
        for (int i = 0; i < slots.Count; i++)
        {
            if (slots[i].item == null)
                return i;
        }
        return -1;
    }

    private int FindFirstOccupiedSlotIndex()
    {
        for (int i = 0; i < slots.Count; i++)
        {
            if (slots[i].item != null)
                return i;
        }
        return -1;
    }

    private int CountOccupiedSlots()
    {
        int count = 0;
        for (int i = 0; i < slots.Count; i++)
        {
            if (slots[i].item != null)
                count++;
        }
        return count;
    }
}
