using System;
using System.Collections.Generic;
using System.Net.Sockets;
using Unity.VisualScripting;
using UnityEngine;

public class Hasher : MonoBehaviour
{
    private Dictionary<Guid, ConnectionInfo> npcHash = new Dictionary<Guid, ConnectionInfo>();
    public static Hasher Instance { get; private set; }
    private bool applicationOver = false;
    public void Awake()
    {
        Instance = this;
    }

    public bool containsNPC(Guid npcID){
        return npcHash.ContainsKey(npcID);
    }   

    public ConnectionInfo getNPCConnection(Guid npcID){
        
        if(containsNPC(npcID)){
            return npcHash[npcID];
        }
        return null;
    }

    private void displayHashedNPCs(){
        foreach (KeyValuePair<Guid, ConnectionInfo> kvp in npcHash){
            Debug.Log("Key: " + kvp.Key + " Value: " + kvp.Value.IsConnected);
        }
    }

    void OnApplicationQuit(){
        foreach (KeyValuePair<Guid, ConnectionInfo> kvp in npcHash){
            kvp.Value.Close();
        }
        npcHash.Clear();
        applicationOver = true;
        Debug.Log("Hasher cleared");
    }

    // private void Update()
    // {
    // }

    public bool HashNPC(Guid npcID, TcpClient clientID)
    {
        //Establish connection and then hash the NPC with clientID
        if (applicationOver || this == null || gameObject == null)
        {
            if (npcHash.Count != 0)
            {
                foreach (KeyValuePair<Guid, ConnectionInfo> kvp in npcHash)
                {
                    kvp.Value.Close();
                }
                npcHash.Clear();
            }
            return false; // Application is quitting or object is destroyed
        }
        if (!containsNPC(npcID))
        {
            Debug.Log("Hashing NPC with ID: " + npcID);
            Debug.Log("Client connected: " + clientID.Connected);
            var connInfo = new ConnectionInfo
            {
                Client = clientID,
                Stream = clientID.Connected ? clientID.GetStream() : null
            };

            npcHash[npcID] = connInfo;
            return true;
        }
        return false;
    }
}
