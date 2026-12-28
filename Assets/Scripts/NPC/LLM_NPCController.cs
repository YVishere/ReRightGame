using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.VisualScripting;
using UnityEngine;

public class LLM_NPCController : MonoBehaviour
{
    private static LLM_NPCController instance;
    public static LLM_NPCController Instance => instance is not null
        ? instance
        : throw new InvalidOperationException("No LLM_NPCController has woken up in the scene. Add exactly one to a shared GameObject such as GameController.");

    void Awake(){
        if (instance is not null && !ReferenceEquals(instance, this))
            throw new InvalidOperationException($"A second LLM_NPCController woke up on '{gameObject.name}' while one already exists on '{instance.gameObject.name}'. Keep exactly one in the scene.");
        instance = this;
    }

    void OnDestroy(){
        if (ReferenceEquals(instance, this)) instance = null;
    }

    private string reformatDialog(List<string> dialog){
        string formatted = "Invoke::: " + dialog[^1] + " ::: ";

        if (dialog.Count > 1){
            formatted += "Context::: ";
            //Indices not included are doodoo for context
            //0 is the dialog to be displayed and the last is the user input
            for (int i = 1; i < dialog.Count-1; i++){
                //What AI says gets appended first
                if (i%2 != 0)
                    formatted += ". You --> " + dialog[i];
                else
                    formatted += ". Player --> " + dialog[i];
            }
        }

        return formatted;
    }

    public async Task<string> getDialog(List<string> userSpeech, Guid npcID, string userMessage){
        string dialog;
        if (constData._tcp)
        {
#pragma warning disable CS0162
            Debug.Log("Still connected to NPC: " + Hasher.Instance.getNPCConnection(npcID).Client.Connected);
            string conversation = reformatDialog(userSpeech);
            Debug.Log("Sending to TCP server ----------- " + conversation);
            dialog = await ServerSocketC.Instance.NPCRequest(conversation, Hasher.Instance.getNPCConnection(npcID).Client, Hasher.Instance.getNPCConnection(npcID).Stream);
#pragma warning restore CS0162
        }
        else
        {
            Debug.Log("Sending to LLM ----------- " + userMessage);
            NPCReply reply = await UnityLLM.Instance.talk2LLMWithContext(new NPCRequest(npcID, userMessage, GameClock.Instance.Now));
            dialog = reply.Text;
        }
        Debug.Log("Got back from LLM --------- " + dialog);
        return dialog;
    }

    public async Task<string> getOpeningLine(List<string> userSpeech, Guid npcID){
        if (constData._tcp)
        {
#pragma warning disable CS0162
            return await getDialog(userSpeech, npcID, constData._NPC_CONVERSATION_OPENER);
#pragma warning restore CS0162
        }
        NPCOpening opening = await UnityLLM.Instance.openConversationWithContext(new NPCOpeningRequest(npcID, GameClock.Instance.Now));
        string repeatNote = opening.IsRepeat ? ", repeated" : "";
        Debug.Log($"Opening from LLM ({opening.Kind}{repeatNote}) --------- {opening.Text}");
        return opening.Text;
    }

    public string generatePersonality(NPCProfile profile){
        if (profile == null)
            throw new ArgumentNullException(nameof(profile), "An AI NPC needs an NPCProfile to build its personality.");
        return profile.BuildSystemPrompt();
    }
}
