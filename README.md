# Photo API

## Encrypted photo paths

Generate a URL-safe encrypted token for a OneDrive-relative path from an RFC1918 network:

```http
GET /api/token/Camera%20Roll/image123.jpg
```

The response contains the token as text. The endpoint validates and normalizes the path but does not download the photo or check that it exists. Tokens use authenticated encryption through ASP.NET Core Data Protection. They are randomized: repeated requests for the same path can return different tokens. There is no per-photo registration or token lookup storage.

Retrieve the photo with `GET /api/photo/{token}` or `GET /api/photo/{token}?width=800`. Invalid, tampered, or undecryptable tokens return 400; nonexistent photos return 404. The original `GET /api/{path}` endpoint is available only to RFC1918 clients. Both image routes apply orientation and strip metadata, and only original images are cached on disk.

## Network access

Only endpoints marked `[AllowPublic]` are reachable from non-RFC1918 addresses; currently this is the token-based photo endpoint. All other requests, including token creation and unmarked endpoints, require an IPv4 client in `10.0.0.0/8`, `172.16.0.0/12`, or `192.168.0.0/16`. IPv4-mapped IPv6 addresses are checked as IPv4. Loopback (`127.0.0.1` and `::1`), IPv6 unique-local addresses, and missing client addresses are not RFC1918 and are denied. A localhost development URL therefore cannot access restricted endpoints; use a private network address.

The decision uses ASP.NET Core's `HttpContext.Connection.RemoteIpAddress`, not arbitrary `X-Forwarded-For` headers. A reverse proxy must only forward a verified client address through correctly configured ASP.NET Core forwarded-header middleware with explicit trusted proxies or networks, and must not be directly bypassable. Otherwise a private-address proxy can make public requests appear private and bypass this restriction. This application does not configure general forwarded-header trust; check hosting integration (including IIS) and proxy configuration before deploying behind one. Network origin is not user authentication.

### Key management and security

Data Protection maintains an encryption key ring, independent of photo or token storage. Its default key location depends on the hosting environment; verify that the application has a persistent key ring before issuing durable links. For containers or multiple instances, configure `DataProtection:KeyRingPath` (environment variable `DataProtection__KeyRingPath`) to a shared persistent directory outside the web root, accessible to all instances. Relative paths resolve against the application content root. Secure and back up the key ring, and preserve old keys during rotation: removing keys makes tokens created with them unreadable. Restored instances must use the same key ring and application name (`PhotoApi`). Explicit file-system key storage disables automatic key encryption at rest; protect the storage with appropriate access controls and encryption.

These tokens do not expire and are bearer links, not a replacement for authentication or authorization. Anyone with a link can request the photo; URLs can appear in browser history, access logs, and referrer headers. Use HTTPS and add access control if photos must be private. A moved or renamed file needs a new token. Previously issued hash URLs no longer work; issue encrypted tokens for those paths. Existing hash-index files are not used or deleted automatically.

