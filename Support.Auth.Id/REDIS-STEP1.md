# Step 1 — Infrastruktur Redis (belum ada fitur P1/P3/P2)

Dokumen ini mencatat kontrak infrastruktur dan cara menguji kondisi Redis mati.
Tidak ada endpoint bisnis yang memakai Redis pada tahap ini.

## Keputusan yang berlaku

| Keputusan | Status |
|---|---|
| Token lama tanpa claim `stamp` **diizinkan** (grace period alami, TTL 30 menit). Validasi B1 nanti harus **skip** bila claim tidak ada — jangan menolak. | Disetujui, belum diimplementasikan (B1 bukan scope Step 1) |
| `Proxy:KnownProxies` / `Proxy:KnownNetworks` sengaja dikosongkan. | Prasyarat **deploy P1**, bukan prasyarat coding |
| Satu instance Redis. Policy eviction (`volatile-ttl`) adalah konfigurasi server, bukan kode. | Belum diterapkan di server |
| Instance kedua / cache murni | Ditunda sampai ada ukuran nyata |

## Kontrak kunci

Format: `auth:v1:<domain>:<entity>:<id>`

Prefix berasal dari `Redis:Prefix` di `appsettings.json` dan dibangun hanya melalui
`IRedisKeyProvider.Build(domain, entity, id)`. Segment tidak boleh mengandung `:`.

Contoh: `IRedisKeyProvider.Build("rl", "login", "<hash>")` → `auth:v1:rl:login:<hash>`.

## Batas layer

- `using StackExchange.Redis` hanya boleh ada di `DI.cs` (composition root) dan
  `src/Services/RedisConnectionService.cs` (implementasi).
- `IConnectionMultiplexer` / `IDatabase` **tidak boleh** muncul di handler, controller,
  domain, atau `Support.Auth.Client`.
- Handler dan controller hanya boleh bergantung pada `Services/Interfaces/`.

Hasil code review Step 1: tidak ada referensi Redis di `Controller/`, `Features/Handler/`,
`Domain/`, atau project `Client`.

## Health check

Endpoint: `GET /health` (anonim).

- `200` + `status: "Healthy"` → Redis terhubung; `latencyMs` berisi angka.
- `503` + `status: "Unhealthy"` → Redis mati/terputus; `latencyMs: null`.

Response hanya memuat `name`, `status`, `description`, dan `latencyMs`.
Connection string, endpoint, dan exception **tidak** dikirim ke response.
Health ini sengaja **hanya** memeriksa Redis — tidak ada probe Postgres.

## Cara uji manual: Redis mati

> **Perhatian:** `Program.cs` memanggil `SeedData.SeedDatabase(app.Services)` saat startup.
> Menjalankan aplikasi akan menyentuh Postgres. Agent tidak menjalankan perintah ini
> karena instruksi Step 1 melarang akses database. Lakukan hanya pada environment
> yang sudah diizinkan.

1. Pastikan tidak ada Redis yang melisten di port yang dipakai. Cara paling aman tanpa
   mengubah file: arahkan ke port yang kosong lewat environment variable.

   PowerShell:
   ```powershell
   $env:Redis__ConnectionString = "localhost:6399"
   dotnet run --project Support.Auth.Id/Support.Auth.Id.csproj
   ```

   Bash:
   ```bash
   Redis__ConnectionString=localhost:6399 dotnet run --project Support.Auth.Id/Support.Auth.Id.csproj
   ```

2. Perhatikan log startup. Karena `Redis:AbortConnect = false`, aplikasi harus tetap
   mulai dan mencatat alamat listen — tidak crash karena Redis absen.

3. Panggil health endpoint:
   ```bash
   curl -i https://localhost:5001/health
   ```

   Ekspektasi: `HTTP/1.1 503`, bodyJSON dengan `status: "Unhealthy"`,
   `description` menyebut `Redis is disconnected.` atau `Redis ping failed.`,
   dan `latencyMs: null`. Pastikan tidak ada connection string di body.

4. Nyalakan Redis (atau kembalikan `Redis__ConnectionString` ke port yang benar).
   Tidak perlu restart aplikasi — `ConnectionMultiplexer` melakukan reconnect otomatis.

5. Ulangi `curl`. Ekspektasi: `HTTP/1.1 200`, `status: "Healthy"`,
   dan `latencyMs` berisi angka milidetik.

6. Terakhir, jalankan code review cepat:
   ```powershell
   rg "StackExchange.Redis|IConnectionMultiplexer|IDatabase" Support.Auth.Id/src
   ```
   Hasil yang diharapkan: hanya `src/Services/RedisConnectionService.cs`.

## Yang belum diverifikasi

Uji runtime poin 1–5 **belum dijalankan** oleh agent. Verifikasi yang sudah dilakukan
adalah `dotnet build` (0 warning, 0 error) dan code review statis.
