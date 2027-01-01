using System;
using System.Collections;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Threading.Tasks;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.TextCore.Text;

public class NPCController : MonoBehaviour, Interactable_intf
{
    [SerializeField] Dialog dialog;
    [SerializeField] List<Vector2> walkPoints;
    [SerializeField] float timerBetweenPattern = 1f;
    [SerializeField] NPCProfile profile;
    [SerializeField] string persistentId;

    public enum NPCState { Idle, Walking, Speaking }
    CharacterMove charMove;
    
    NPCState state;
    float idleTimer = 0f;
    int currentPattern = 0;
    public event Action OnNPCInteractStart;
    public event Action OnNPCInteractEnd;

    private CharacterAnimator animator;

    private InteractManager[] interactManagers;
    private bool isAI = false;

    public Guid npcID { get; private set; }
    private string persistentIdClaimedBy;
    private bool persistentIdClaimed => persistentIdClaimedBy != null;
    public NPCProfile Profile => profile;

    private bool stopRetrying = false;
    private string npcPersonality;

    public void Interact(Transform initiator)
    {
        //Disable interact unless the player is in the interaction zone

        var canInteract = false;

        foreach (var interactManager in interactManagers)
        {
            if (interactManager.canInteract)
            {
                canInteract = true;
            }
        }

        if (!canInteract)
        {
            return;
        }

        //To account for floating point inaccuracies
        if ((float)Math.Round(Mathf.Abs(initiator.position.x - transform.position.x), 3) == 1f)
        {
            transform.position = new Vector3(transform.position.x, initiator.position.y, transform.position.z);
        }

        if ((float)Math.Round(Mathf.Abs(initiator.position.y - transform.position.y), 3) == 1f)
        {
            transform.position = new Vector3(initiator.position.x, transform.position.y, transform.position.z);
        }

        var oldState = state;
        OnNPCInteractStart?.Invoke();
        state = NPCState.Speaking;
        charMove.lookTowards(initiator.position);

        Action onConversationEnd = () =>
        {
            idleTimer = 0f;
            state = oldState;
            OnNPCInteractEnd?.Invoke();
            charMove.restoreOldLookTowards();
        };

        if (isAI)
            StartCoroutine(DialogManager.Instance.OpenAIDialog(dialog, npcID, onConversationEnd));
        else
            StartCoroutine(DialogManager.Instance.ShowDialog(dialog, npcID, onConversationEnd));
    }

    private void dialogBecomesContext()
    {
        if (profile == null)
            throw new InvalidOperationException($"AI NPC '{gameObject.name}' has no NPCProfile assigned. Create one via Assets > Create > ReRight > NPC Profile and drag it into the Profile field.");
        npcPersonality = LLM_NPCController.Instance.generatePersonality(profile);
        dialog = new Dialog();
        dialog.initFirst(npcPersonality);
    }

    private void Awake()
    {
        charMove = GetComponent<CharacterMove>();
        animator = GetComponent<CharacterAnimator>();
        GetComponent<NpcInit>()?.Init();
        interactManagers = GetComponentsInChildren<InteractManager>();
        npcID = PersistentId.Parse(persistentId, PersistentIdOwner);
        PersistentIdRegistry.Claim(npcID, PersistentIdOwner);
        persistentIdClaimedBy = PersistentIdOwner;
    }

    private string PersistentIdOwner => $"NPC '{gameObject.name}' in scene '{gameObject.scene.name}'";

    public void AssignPersistentId(Guid id)
    {
        if (persistentIdClaimed)
            throw new InvalidOperationException($"{PersistentIdOwner} already woke up with id {npcID}. Assign the id on an inactive instance, before activating it.");
        if (id == Guid.Empty)
            throw new ArgumentException($"{PersistentIdOwner} cannot take the empty GUID as its id.", nameof(id));
        persistentId = id.ToString("D");
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (string.IsNullOrEmpty(persistentId))
            UnityEditor.EditorApplication.delayCall += AssignMissingPersistentIdInEditor;
    }

    private void AssignMissingPersistentIdInEditor()
    {
        if (this == null || Application.isPlaying || !string.IsNullOrEmpty(persistentId) || !IsSceneObjectInEditor())
            return;
        WritePersistentIdInEditor(Guid.NewGuid(), "Assign NPC persistent id");
    }

    [ContextMenu("Regenerate persistent id")]
    private void RegeneratePersistentId()
    {
        if (Application.isPlaying)
            throw new InvalidOperationException($"{PersistentIdOwner}: regenerate the persistent id outside Play Mode.");
        if (!IsSceneObjectInEditor())
            throw new InvalidOperationException($"{PersistentIdOwner}: persistent ids belong to scene objects, not prefab assets. Regenerate it on the instance in the scene.");
        Guid previous = string.IsNullOrEmpty(persistentId) ? Guid.Empty : PersistentId.Parse(persistentId, PersistentIdOwner);
        Guid replacement = Guid.NewGuid();
        WritePersistentIdInEditor(replacement, "Regenerate NPC persistent id");
        Debug.LogWarning($"{PersistentIdOwner}: persistent id changed from {previous} to {replacement}. Existing save files no longer recognise this NPC.");
    }

    private bool IsSceneObjectInEditor()
    {
        return !UnityEditor.PrefabUtility.IsPartOfPrefabAsset(this)
            && UnityEditor.SceneManagement.PrefabStageUtility.GetPrefabStage(gameObject) == null
            && gameObject.scene.IsValid();
    }

    private void WritePersistentIdInEditor(Guid id, string undoLabel)
    {
        UnityEditor.Undo.RecordObject(this, undoLabel);
        persistentId = id.ToString("D");
        UnityEditor.EditorUtility.SetDirty(this);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
    }
#endif

    private void Start()
    {
        if (gameObject.CompareTag("NPC_AI"))
        {
            isAI = true;
            dialogBecomesContext();
            if (constData._tcp)
            {
#pragma warning disable CS0162
                _ = establishAndStoreConnection();
#pragma warning restore CS0162
            }
            else
            {
                UnityLLM.Instance.CreateNPCContext(npcID, profile.DisplayName, npcPersonality, NPCMemoryTrait.FromGameMinutes(profile.MemoryHalfLifeGameMinutes));
            }
        }

    }

    private async Task establishAndStoreConnection()
    {
        Debug.Log("Establishing NPC connection");
        TcpClient client = await ServerSocketC.Instance.connectToServer(3, false);
        while (client == null && !stopRetrying)
        {
            Debug.Log("Establishing NPC connection");
            client = await ServerSocketC.Instance.connectToServer(3, false);
        }
        Hasher.Instance.HashNPC(npcID, client);
    }

    private void Update()
    {
        charMove.HandleUpdate();
        if (state == NPCState.Idle)
        {
            idleTimer += Time.deltaTime;
            if (idleTimer >= timerBetweenPattern)
            {
                idleTimer = 0f;
                if (walkPoints.Count > 0)
                {
                    StartCoroutine(Walk());
                }
            }
        }
    }

    IEnumerator Walk()
    {
        state = NPCState.Walking;

        var targetPos = new Vector3(walkPoints[currentPattern].x, walkPoints[currentPattern].y, 0);
        targetPos += transform.position;

        yield return charMove.Move(walkPoints[currentPattern]);

        while (transform.position != targetPos)
        {
            var adjust = targetPos - transform.position;
            yield return charMove.Move(new Vector2(adjust.x, adjust.y));
        }
        currentPattern = (currentPattern + 1) % walkPoints.Count;

        state = NPCState.Idle;
    }
    
    private void OnDestroy()
    {
        if (persistentIdClaimed)
        {
            PersistentIdRegistry.Release(npcID, persistentIdClaimedBy);
            persistentIdClaimedBy = null;
        }

        if (gameObject == null || this == null) return;

        if (isAI)
        {
            if (constData._tcp)
            {
#pragma warning disable CS0162
                Debug.Log("NPCController: OnDestroy - Stopping NPC connection");
                stopRetrying = true;
#pragma warning restore CS0162
            }
            else
            {
                UnityLLM.Instance.CloseNPCContext(npcID);
                Debug.Log("NPCController: OnDestroy - Closed NPC llama.cpp context");
            }
        }
    }
}
