using System.Collections.Generic;
using System.Collections.Concurrent; // Add this
using UnityEngine;
using NativeWebSocket;

public class IMUReceiver : MonoBehaviour
{
    private WebSocket websocket;
    private string wsUrl = "ws://172.20.10.3:8766";
    // private int debugCounter = 0;

    // Using a Queue so we don't miss any of those 416 samples!
    public ConcurrentQueue<string> DataQueue = new ConcurrentQueue<string>();

    void Start()
    {
        websocket = new WebSocket(wsUrl);

        websocket.OnOpen += () => Debug.Log("<color=cyan>WS Connected!</color>");
        websocket.OnError += (e) => Debug.LogError("<color=red>WS Error: </color>" + e);
        websocket.OnClose += (c) => Debug.Log("<color=yellow>WS Closed: </color>" + c);

        websocket.OnMessage += (bytes) =>
        {
            string message = System.Text.Encoding.UTF8.GetString(bytes);
            DataQueue.Enqueue(message);
        };

        ConnectWebSocket();
    }

    async void ConnectWebSocket() { await websocket.Connect(); }

    void Update()
    {
#if !UNITY_WEBGL || UNITY_EDITOR
        websocket?.DispatchMessageQueue();
#endif

        // LOGGING TEST
        // if (DataQueue.Count > 0)
        // {
            // debugCounter++;
            // if (debugCounter >= 100) // Only log every 100th message
            // {
                // if (DataQueue.TryPeek(out string msg))
                // {
                    // Debug.Log($"<color=green>IMU Pulse:</color> {msg} | Queue Depth: {DataQueue.Count}");
                // }
                // debugCounter = 0;
            // }
        //}
    }

    private void OnApplicationQuit() { websocket?.Close(); }
}
