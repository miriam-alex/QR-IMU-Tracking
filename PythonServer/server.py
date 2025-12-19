import asyncio
import websockets
from websockets.exceptions import ConnectionClosed
import socket

# Store Unity clients
unity_clients = set()
tinypico_client = None

def get_lan_ip():
    s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    try:
        s.connect(("8.8.8.8", 80))
        lan_ip = s.getsockname()[0]
    except Exception:
        lan_ip = "127.0.0.1"
    finally:
        s.close()
    return lan_ip

async def tinypico_handler(websocket):
    global tinypico_client
    tinypico_client = websocket
    print(f"--- TinyPico Connected [{websocket.remote_address[0]}] ---")

    garbage_count = 0
    try:
        async for message in websocket:
            # Check if it's the expected IMU format
            if "A:" in message and "G:" in message:
                if unity_clients:
                    tasks = [client.send(message) for client in unity_clients]
                    await asyncio.gather(*tasks, return_exceptions=True)
            else:
                garbage_count += 1
                if garbage_count % 100 == 1:
                    print(f"⚠️ Actual Garbage: {message}")
    except ConnectionClosed:
        print("Connection closed.")
    finally:
        tinypico_client = None

async def unity_handler(websocket):
    unity_clients.add(websocket)
    print(f"--- Unity Client Connected [{websocket.remote_address[0]}] ---")
    try:
        async for _ in websocket:
            pass 
    except ConnectionClosed:
        pass
    finally:
        unity_clients.remove(websocket)
        print("Unity Client removed.")

async def main():
    ip = get_lan_ip()
    print(f"\n=======================================")
    print(f"  RELAY STARTING ON: {ip}")
    print(f"  PICO PORT: 8765 | UNITY PORT: 8766")
    print(f"=======================================\n")

    # Set ping_interval to None to prevent the server from 
    # dropping connections during high-traffic bursts
    async with websockets.serve(tinypico_handler, "0.0.0.0", 8765, ping_interval=None), \
               websockets.serve(unity_handler, "0.0.0.0", 8766, ping_interval=None):
        await asyncio.Future() 

if __name__ == "__main__":
    try:
        asyncio.run(main())
    except KeyboardInterrupt:
        print("\nRelay stopped by user.")