# Photo API

## Encrypted photo paths

Generate a URL-safe encrypted token for a OneDrive-relative path:

```http
POST /api/photo-tokens
Content-Type: application/json

{"path":"Camera Roll/image123.jpg"}
```

The response is `{"token":"<encrypted token>"}`. The endpoint validates and normalizes the path but does not download the photo or check that it exists. Tokens use authenticated encryption through ASP.NET Core Data Protection. They are randomized: repeated requests for the same path can return different tokens. There is no per-photo registration or token lookup storage.

Retrieve the photo with `GET /api/photo-tokens/{token}` or `GET /api/photo-tokens/{token}?width=800`. Invalid, tampered, or undecryptable tokens return 400; nonexistent photos return 404. The original `GET /api/{path}` endpoint remains available. Both image routes apply orientation and strip metadata, and only original images are cached on disk.

### Key management and security

Data Protection maintains an encryption key ring, independent of photo or token storage. Its default key location depends on the hosting environment; verify that the application has a persistent key ring before issuing durable links. For containers or multiple instances, configure `DataProtection:KeyRingPath` (environment variable `DataProtection__KeyRingPath`) to a shared persistent directory outside the web root, accessible to all instances. Relative paths resolve against the application content root. Secure and back up the key ring, and preserve old keys during rotation: removing keys makes tokens created with them unreadable. Restored instances must use the same key ring and application name (`PhotoApi`). Explicit file-system key storage disables automatic key encryption at rest; protect the storage with appropriate access controls and encryption.

These tokens do not expire and are bearer links, not a replacement for authentication or authorization. Anyone with a link can request the photo; URLs can appear in browser history, access logs, and referrer headers. The path-based endpoint is also still accessible. Use HTTPS and add access control if photos must be private. A moved or renamed file needs a new token. Previously issued hash URLs no longer work; issue encrypted tokens for those paths. Existing hash-index files are not used or deleted automatically.

