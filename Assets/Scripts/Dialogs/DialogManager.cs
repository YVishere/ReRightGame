using System;
using System.Collections;
using System.Threading.Tasks;
using TMPro;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class DialogManager : MonoBehaviour
{
    [SerializeField] GameObject dialogBox;
    [SerializeField] TMP_Text dialogText;
    [SerializeField] TMP_InputField userInput;
    [SerializeField] int lettersPerSecond;

    public event Action OnShowDialog;
    public event Action OnCloseDialog;

    public static DialogManager Instance { get; private set; }

    int currentLine = 0;
    bool isTyping;
    Dialog currentDialog; 
    Guid currentNpcID;
    Action onFinishSpeaking;

    private bool isAI = false;

    public bool isShowing { get; private set; }
    private void Awake(){
        Instance = this;
        userInput.characterLimit = LLMConstData._USER_LLM_INPUT_CHAR_LIM;
    }

    public void HandleUpdate(){
        if (isAI){
            if (Input.GetKeyDown(KeyCode.Return) && !isTyping){
                if (userInput.text == ""){
                    closeDialog();
                }
            }
            return;
        }
        if ((Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Return)) && !isTyping){
            ++currentLine;
            if (currentLine < currentDialog.Lines.Count){
                StartCoroutine(TypeDialog(currentDialog.Lines[currentLine], false, currentNpcID));
            }
            else{
                closeDialog();
            }
        }
    }

    private void closeDialog(){
        currentLine = 0;
        dialogBox.SetActive(false);
        userInput.gameObject.SetActive(false);
        isShowing = false;
        onFinishSpeaking?.Invoke();
        OnCloseDialog?.Invoke();
    }

    private IEnumerator waitForDialog(Task<string> asyncFunc, Action<string> onSuccess, Action<Exception> onFailure){
        while (!asyncFunc.IsCompleted){
            dialogText.text = "...";
            yield return null;
        }

        userInput.text = "";
        if (asyncFunc.IsFaulted){
            onFailure(asyncFunc.Exception.GetBaseException());
        }
        else if (asyncFunc.IsCanceled){
            onFailure(new TaskCanceledException(asyncFunc));
        }
        else{
            try{
                onSuccess(asyncFunc.Result);
            }
            catch (Exception e){
                onFailure(e);
            }
        }
    }

    private void openDialogBox(Dialog dialog, Guid npcID, Action onFinish, bool isAi){
        onFinishSpeaking = onFinish;

        isAI = isAi;
        OnShowDialog?.Invoke();

        isShowing = true;
        dialogBox.SetActive(true);
        if (isAi){
            userInput.gameObject.SetActive(true);
        }

        currentDialog = dialog;
        currentNpcID = npcID;
    }

    private static void rememberAIReply(Dialog dialog, string reply){
        if (constData._tcp){
#pragma warning disable CS0162
            dialog.append(reply);
#pragma warning restore CS0162
        }
        dialog.replaceFirst(reply);
    }

    private static void rememberPlayerMessage(Dialog dialog, string playerMessage){
        if (constData._tcp){
#pragma warning disable CS0162
            dialog.append(playerMessage);
#pragma warning restore CS0162
        }
    }

    public IEnumerator OpenAIDialog(Dialog dialog, Guid npcID, Action onFinish){
        yield return new WaitForEndOfFrame();
        openDialogBox(dialog, npcID, onFinish, true);

        Exception openingFailure = null;
        yield return StartCoroutine(waitForDialog(LLM_NPCController.Instance.getOpeningLine(dialog.Lines, npcID),
            (result) => rememberAIReply(dialog, result),
            (failure) => openingFailure = failure));
        if (openingFailure != null){
            Debug.LogException(openingFailure);
            closeDialog();
            yield break;
        }
        StartCoroutine(TypeDialog(dialog.Lines[0], true, npcID, onFinish, dialog));
    }

    public IEnumerator ShowDialog(Dialog dialog, Guid npcID, Action onFinish = null, bool isAi = false, string userMessage = null){
        yield return new WaitForEndOfFrame();
        openDialogBox(dialog, npcID, onFinish, isAi);

        if (isAi){
            Exception dialogFailure = null;
            yield return StartCoroutine(waitForDialog(LLM_NPCController.Instance.getDialog(dialog.Lines, npcID, userMessage),
                (result) => rememberAIReply(dialog, result),
                (failure) => dialogFailure = failure));
            if (dialogFailure != null){
                Debug.LogException(dialogFailure);
                closeDialog();
                yield break;
            }
        }
        StartCoroutine(TypeDialog(dialog.Lines[0], isAi, npcID, onFinish, dialog));
    }

    private void clearInputField(){
        userInput.text = "";
    }

    private IEnumerator waitForInput(KeyCode key = KeyCode.Return){
        while (!Input.GetKeyDown(key)){
            yield return null;
        }
    }

    public IEnumerator TypeDialog(string dialog, bool isAi, Guid npcID, Action onFinish = null, Dialog dialogObj = null){
        isTyping = true;
        clearInputField();
        dialogText.text = "";
        foreach(var letter in dialog.ToCharArray()){
            dialogText.text += letter;
            yield return new WaitForSeconds(1f/lettersPerSecond);
            if (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Return)){
                dialogText.text = dialog;
                break;
            }
        }
        isTyping = false;
        //Halt
        if (isAi){
            yield return StartCoroutine(waitForInput());
            string userText = userInput.text;
            
            // Check if user input is empty or whitespace - end dialog if so
            if (string.IsNullOrEmpty(userText.Trim())){
                closeDialog();
                yield break;
            }
            
            rememberPlayerMessage(dialogObj, userText);
            yield return StartCoroutine(ShowDialog(dialogObj, npcID, onFinish, isAi, userText));
        }
    }
}