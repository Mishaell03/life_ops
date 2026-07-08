import asyncio
import json

import websockets


async def main():
    code = input("Enter your code: ")

    url = f"ws://localhost:8000/api/v1/ws/qr?code={code}&language=ru"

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