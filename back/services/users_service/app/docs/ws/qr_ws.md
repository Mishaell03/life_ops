# WebSocket `/qr`

WebSocket для передачи данных устройства по QR-коду. Используется новым устройством для получения session и криптографических данных после того, как старое устройство завершает передачу.

---

### Подключение
```text
ws://<host>/api/v1/ws/qr?code=<QR_CODE>
wss://<host>/api/v1/ws/qr?code=<QR_CODE>
```

- **Query Parameter**
  - `code` (string) — QR код устройства, сгенерированный на сервере.
---

### Успешная передача

```json
{
    "session": "string",
    "salt": "base64 string",
    "encrypted_master_key": "base64 string",
    "nonce": "base64 string",
    "tag": "base64 string"
}
```