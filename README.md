# E-commerce Backend (.NET)

.NET 9 e-ticaret REST API'si. [`docs/API_CONTRACT.md`](docs/API_CONTRACT.md)'deki ortak sözleşmeyi Spring ikiziyle (`backend-spring`) birebir uygular; vitrin (`temp-shop-net`) yalnızca API adresini değiştirerek ikisinden birine bağlanır.

İnceleme raporu: https://mihrimatrix.github.io/backend-dotnet/

## Neler var

- **Kimlik ve Güvenlik:** JWT (HS256) + rotasyonlu ve yeniden kullanım tespitli refresh token (`/api/auth/refresh`), tek cihazdan çıkışta gerçek JWT iptali (`/api/auth/logout`), `logout-all-devices`, şifre sıfırlama (`/api/auth/forgot-password`, `/api/auth/reset-password`), e-posta doğrulama, RFC 6238 TOTP 2FA (`/api/security/2fa/setup`, `/enable-2fa`, `/disable-2fa`), kullanıcı profili ve admin kullanıcı yönetimi (`/api/user/*`). Rol hem DB'den hem `Auth:AdminEmails` listesinden çözülür (üretimde demo e-postalar yasaktır). 15 dakika içinde art arda 5 hatalı girişte hesap kilitlenir (429 `RATE_LIMITED`).
- **E-Ticaret Domain:** Sipariş anlık görüntüsü (adres/ödeme/ürün snapshot), ayrı fatura adresi, kupon kodları (`/api/coupon/*`), KDV kırılımlı fatura (`/api/order/{id}/invoice`), durum makinesi koruması ve ödeme iadesi, ürün varyantları ve çoklu görseller, favori fiyat/stok bildirimleri, yorum faydalı oylama, eksiksiz destek talebi mesajlaşması, FAQ/makale CRUD ve kalıcı iletişim mesajları.
- **Veri:** EF Core. Geliştirmede SQLite (`EnsureCreated`), Docker/üretimde PostgreSQL (migration'lar `Migrations/` altında).
- **Önbellek:** Redis katalog önbelleği (isteğe bağlı; erişilemezse health `Degraded` olur, API çalışmaya devam eder). Sipariş, yorum ve kategori değişimlerinde otomatik temizlenir.
- **Mesajlaşma:** Sipariş olayları transactional outbox'a yazılır, PostgreSQL'de `FOR UPDATE SKIP LOCKED` kilidi ve üstel geri çekilme (exponential backoff) ile MassTransit/RabbitMQ üzerinden yayınlanır. Dead-letter inceleme/yeniden kuyruklama `/api/admin/outbox/*` altındadır; tüketici servisleri kullanıcı tercihlerine göre e-posta bildirimi gönderir.
- **Gözlemlenebilirlik:** Serilog, korelasyon kimliği (`X-Correlation-ID`), canlı DB/HTTP Prometheus metrikleri (`/actuator/prometheus`, `/api/metrics`, `/api/metrics/custom`), veritabanı/Redis/RabbitMQ sağlık ve hazırlık uçları (`/health`, `/actuator/health`, `/api/health[/ready|/live]`).
- **HTTP:** IP başına genel ve kimlik uçlarına özel (`RateLimit:AuthRequestsPerMinute`) sabit pencere hız limiti, CORS, güvenlik başlıkları, tek tip hata zarfı.

## Hızlı başlangıç

### Yerel (SQLite, harici servis gerekmez)

```bash
dotnet run --project EcommerceBackend.csproj
# http://localhost:5000  ·  Swagger: http://localhost:5000/swagger
```

`appsettings.Development.json`: SQLite (`ecommerce.db`), InMemory mesajlaşma, demo lojistik açık. `EnsureCreated` mevcut dosyaya yeni kolon eklemediği için eski dosyalar açılışta `SqliteCartItemsBootstrap` ile yükseltilir; yeni şema değişikliklerini oraya da ekleyin (ya da `ecommerce.db`'yi silin).

> Makinede yalnızca .NET 10 runtime varsa: `DOTNET_ROLL_FORWARD=Major dotnet run ...`

### Docker (PostgreSQL + Redis + RabbitMQ + isteğe bağlı Monitoring)

```bash
docker compose up --build -d                        # temel stack
docker compose --profile monitoring up --build -d   # + Prometheus & Grafana
```

| Servis | Adres |
|---|---|
| API | http://localhost:5000 |
| PostgreSQL | localhost:5432 |
| Redis | localhost:16379 |
| RabbitMQ yönetim | http://localhost:15672 |
| Prometheus (`monitoring` profili) | http://localhost:9090 |
| Grafana (`monitoring` profili) | http://localhost:3001 |

Compose API'yi `Development` ortamında çalıştırır (Swagger açık, hata ayrıntısı döner). Üretim için kullanmayın.

## Demo hesapları

`DataSeeder` **yalnızca Production dışındaki ortamlarda** çalışır ve şu hesapları idempotent olarak oluşturur:

| E-posta | Şifre | Rol |
|---|---|---|
| admin@example.com | admin123 | Admin |
| manager@shop.demo | Manager123! | Admin |
| user1@example.com … user4@example.com | user123 | User |
| support@shop.demo · demo.buyer@shop.local · staff@shop.demo | Support123! · Buyer123! · Staff123! | User |

Ek demo verisi (sipariş, yorum, kart…): `dotnet run -- seed-demo` (`--force` ile yeniden).

## Üretim yapılandırması

`appsettings.Production.json` secret veya demo admin e-postası içermez. Ortam değişkenleri:

| Değişken | Not |
|---|---|
| `Jwt__Key` | Zorunlu, en az 32 bayt. Repodaki örnek anahtarla uygulama açılmaz. |
| `ConnectionStrings__DefaultConnection` | Zorunlu, PostgreSQL bağlantısı (boşsa başlangıçta hata verir) |
| `RabbitMq__Host`, `RabbitMq__Username`, `RabbitMq__Password` | `Transport=RabbitMq` iken zorunlu |
| `Redis__ConnectionString` | İsteğe bağlı |
| `Auth__AdminEmails__0`, `__1`… | Gerçek yönetici e-postaları (üretimde demo e-postalar kabul edilmez) |
| `Email__SmtpHost`, `Email__SmtpPort`, `Email__SmtpUser`, `Email__SmtpPassword`, `Email__FromAddress` | İsteğe bağlı; boşsa e-postalar yapılandırılmış loga yazılır |
| `ALLOWED_ORIGINS` | CORS, virgülle ayrılmış |
| `ForwardedHeaders__KnownProxies__0`… | Reverse proxy loopback değilse, gerçek istemci IP'si için |

Migration'lar uygulama açılışında (`MigrateAsync`) uygulanır; elle: `./scripts/migrate.sh`.

## Geliştirme

```bash
dotnet tool restore                          # dotnet-ef
dotnet build EcommerceBackend.sln
dotnet test EcommerceBackend.sln             # Birim testleri + Testcontainers entegrasyon testleri (Docker gerekir)
dotnet ef migrations add <Ad> --project EcommerceBackend.csproj
node scripts/contract-smoke.mjs run http://localhost:5000 out-dotnet.json   # sözleşme testi
```

CI (`.github/workflows/ci.yml`) her PR'da build, birim ve entegrasyon testleri, bekleyen migration kontrolü ve sözleşme smoke testini çalıştırır.

## Proje yapısı

Tek ana API projesi (`EcommerceBackend.csproj`) + birim ve entegrasyon test projeleri:

```
Domain/Entities          EF entity'leri
Application/             DTO'lar, servisler, güvenlik (TOTP/hash), seçenekler, hata kodları, JSON ayarları
Infrastructure/          DbContext, seed, middleware, e-posta, mesajlaşma/outbox, Redis, controller'lar
Migrations/              PostgreSQL migration'ları
tests/                   Birim testleri (UnitTests) ve entegrasyon testleri (xUnit + Testcontainers)
scripts/                 Docker, migration, test ve smoke script'leri (.sh / .ps1)
monitoring/              Prometheus ve Grafana yapılandırması
docs/                    API sözleşmesi ve GitHub Pages raporu
```
