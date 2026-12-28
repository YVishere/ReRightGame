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

    //Unique ID for each NPC
    public Guid npcID { get; private set; }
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

        if (canResumeLLMConversation())
            StartCoroutine(DialogManager.Instance.ResumeDialog(dialog, npcID, onConversationEnd));
        else
            StartCoroutine(DialogManager.Instance.ShowDialog(dialog, npcID, onConversationEnd, isAI, constData._NPC_CONVERSATION_OPENER));
    }

    private bool canResumeLLMConversation()
    {
        if (!isAI || constData._tcp) return false;
#pragma warning disable CS0162
        return UnityLLM.Instance.CanResumeConversation(npcID, GameClock.Instance.Now);
#pragma warning restore CS0162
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
        npcID = Guid.NewGuid();
    }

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
                UnityLLM.Instance.CreateNPCContext(npcID, npcPersonality, NPCMemoryTrait.FromGameMinutes(profile.MemoryHalfLifeGameMinutes));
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
