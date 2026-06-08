import asyncio
import json

import websockets


async def main():
    code = "E2I-JX1edO-Oow"

    url = f"ws://localhost:8000/api/v1/ws/qr?code={code}"

    print(f"Connecting to {url}")

    try:
        async with websockets.connect(url) as websocket:
            print("WS connected")

            while True:
                message = await websocket.recv()
                print("RAW:", message)

                try:
                    data = json.loads(message)
                    print("JSON:", json.dumps(data, ensure_ascii=False, indent=2))
                except json.JSONDecodeError:
                    print("Not JSON")

    except websockets.exceptions.ConnectionClosed as e:
        print(f"WS closed: code={e.code}, reason={e.reason}")

    except Exception as e:
        print(f"WS error: {type(e).__name__}: {e}")


if __name__ == "__main__":
    asyncio.run(main())