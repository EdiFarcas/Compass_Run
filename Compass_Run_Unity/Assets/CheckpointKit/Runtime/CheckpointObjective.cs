using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;

namespace CompassRun.Checkpoints
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RingSocketInteractor))]
    public sealed class CheckpointObjective : MonoBehaviour
    {
        [Tooltip("Optional. When empty, uses the checkpoint parent name (for example CP1 from TrailGenerator).")]
        [SerializeField] string checkpointId;
        [SerializeField] Renderer indicator;
        [Tooltip("The visible flag mesh. Its colored material turns green on validation.")]
        [SerializeField] Renderer checkpointFlag;
        [Min(0)] [SerializeField] int checkpointFlagMaterialIndex;
        MaterialPropertyBlock originalFlagColors;
        MaterialPropertyBlock flagColors;
        [SerializeField] Color waitingColor = new Color(.05f, .6f, 1f);
        [SerializeField] Color completedColor = new Color(.1f, 1f, .2f);
        [SerializeField] UnityEvent onValidated = new UnityEvent();
        RingSocketInteractor socket;
        MaterialPropertyBlock colors;
        public bool IsCompleted { get; private set; }
        // Optional course policy. No dependency on the scene/gameplay assembly.
        public System.Func<CheckpointObjective, bool> ValidationPolicy { get; set; }
        public bool CanValidate() => !IsCompleted && (ValidationPolicy == null || ValidationPolicy(this));
        public string CheckpointId => string.IsNullOrWhiteSpace(checkpointId) ? (transform.parent ? transform.parent.name : name) : checkpointId;
        public UnityEvent OnValidated => onValidated;

        void Awake()
        {
            socket = GetComponent<RingSocketInteractor>();
            if (checkpointFlag)
            {
                originalFlagColors = new MaterialPropertyBlock();
                checkpointFlag.GetPropertyBlock(originalFlagColors, checkpointFlagMaterialIndex);
                flagColors = new MaterialPropertyBlock();
            }
        }
        void OnEnable()
        {
            if (!socket) socket = GetComponent<RingSocketInteractor>();
            socket.selectEntered.AddListener(Validate);
            RefreshIndicator();
        }
        void OnDisable() { if (socket) socket.selectEntered.RemoveListener(Validate); }
        void Validate(SelectEnterEventArgs args)
        {
            if (!args.interactableObject.transform.GetComponent<CheckpointRing>() || !CanValidate()) return;
            CompleteInternal();
        }

        /// <summary>Debug helper to validate this checkpoint through the exact same course validation flow.</summary>
        public bool TryDebugValidate()
        {
            if (!CanValidate()) return false;
            CompleteInternal();
            return true;
        }

        void CompleteInternal()
        {
            IsCompleted = true;
            RefreshIndicator();
            Debug.Log("Checkpoint validat: " + CheckpointId, this);

            if (CheckpointId.ToString() == "CP1")
            {
                GameObject.Find("Manager_Ceata")?.SendMessage("MarcheazaCP1Validat", SendMessageOptions.DontRequireReceiver);
                GameObject.Find("Manager_Furtuna")?.SendMessage("MarcheazaCP1Validat", SendMessageOptions.DontRequireReceiver);
            }

            onValidated.Invoke();
        }
        /// <summary>Starts a new attempt. Removing the ring alone does not undo a visited checkpoint.</summary>
        public void ResetObjective() { IsCompleted = false; RefreshIndicator(); }
        void RefreshIndicator()
        {
            if (checkpointFlag && originalFlagColors != null)
            {
                if (IsCompleted)
                {
                    checkpointFlag.GetPropertyBlock(flagColors, checkpointFlagMaterialIndex);
                    flagColors.SetColor("_BaseColor", completedColor);
                    flagColors.SetColor("_Color", completedColor);
                    checkpointFlag.SetPropertyBlock(flagColors, checkpointFlagMaterialIndex);
                }
                else checkpointFlag.SetPropertyBlock(originalFlagColors, checkpointFlagMaterialIndex);
            }
            if (!indicator) return;
            if (colors == null) colors = new MaterialPropertyBlock();
            indicator.GetPropertyBlock(colors);
            var color = IsCompleted ? completedColor : waitingColor;
            colors.SetColor("_BaseColor", color);
            colors.SetColor("_Color", color);
            indicator.SetPropertyBlock(colors);
        }
    }
}
