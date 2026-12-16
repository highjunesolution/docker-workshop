# 🐳 Workshop 13 — Nginx Reverse Proxy + ASP.NET Core + SQL Server

> วาง **Nginx เป็นทางเข้า HTTP ของระบบ** แล้วให้ Nginx, API และ SQL Server สื่อสารกันผ่าน Docker Network พร้อมฝึกอ่าน Proxy Config และวิเคราะห์ `502 Bad Gateway`

ต่อจาก [Workshop 12](../workshop12-api/README.md) ที่ Browser เรียก API ผ่าน Host Port 8080 รอบนี้จะเรียกผ่าน Nginx โดยเปิด Host Port ให้ Nginx เพียง Service เดียว และแยก Network สำหรับ API กับ Database

| ส่วนประกอบ | Configuration ในโปรเจกต์นี้ |
| --- | --- |
| **ทางเข้าจาก Browser** | `http://localhost:8090` → Nginx Container Port 80 |
| **Reverse Proxy** | `nginx:alpine` ส่ง Request ไป `api:8080` |
| **API** | ASP.NET Core .NET 10 พร้อม `/health` และ Employees API |
| **Database** | SQL Server 2025 ผ่าน `sqlserver,1433` |
| **Network** | `frontend`: Nginx ↔ API / `backend`: API ↔ SQL Server |
| **Persistence** | Named Volume `sqlserver-data` |

<a id="contents"></a>

## 📑 สารบัญ

- [เตรียมตัวและภาพรวมระบบ](#overview)
- [ส่วนที่ 1 · Reverse Proxy และ Health Endpoint — ขั้นตอน 1–4](#basics)
- [ส่วนที่ 2 · อ่าน Nginx Config — ขั้นตอน 5–14](#nginx-config)
- [ส่วนที่ 3 · Compose, Ports และ Networks — ขั้นตอน 15–21](#compose)
- [ส่วนที่ 4 · เริ่มระบบและทดสอบ — ขั้นตอน 22–27](#testing)
- [ส่วนที่ 5 · วิเคราะห์ 502 และ Reload Config — ขั้นตอน 28–33](#debugging)
- [ส่วนที่ 6 · ทบทวน Architecture — ขั้นตอน 34–36](#architecture)
- [Mini Challenge 13](#challenge)
- [ต่อยอดเป็น HTTPS/TLS](#https)
- [Checklist และแนวทางเรียนต่อ](#checklist)

---

<a id="overview"></a>

## 🧭 เตรียมตัวและภาพรวมระบบ

ใช้ Docker ในโหมด **Linux containers** และ Docker Compose คำสั่งฝั่งเครื่องในเอกสารนี้ใช้ **PowerShell** โดยเริ่มจากโฟลเดอร์ `docker-workshop`

```powershell
docker version
docker compose version
cd workshop13-nginx_reverse_proxy
```

### Architecture ที่เราจะได้

```mermaid
flowchart TB
    browser["Browser / Postman<br/>http://localhost:8090"]

    subgraph frontend["frontend network"]
        nginx["Nginx<br/>Container Port 80"]
        api["ASP.NET Core API<br/>Container Port 8080"]
        nginx -->|"HTTP · api:8080"| api
    end

    subgraph backend["backend network · internal: true"]
        database[("SQL Server<br/>sqlserver:1433")]
    end

    browser -->|"Host 8090 → Container 80"| nginx
    api -->|"Server=sqlserver,1433"| database
    database --> volume[("sqlserver-data<br/>Named Volume")]

    classDef proxy fill:#dbeafe,stroke:#2563eb,color:#1e3a8a
    classDef data fill:#dcfce7,stroke:#16a34a,color:#14532d
    class nginx,api proxy
    class database,volume data
```

**อ่านภาพ:** Nginx กับ API แชร์ `frontend` ส่วน API กับ SQL Server แชร์ `backend` ทำให้ API เป็น Service ที่อยู่ทั้งสอง Network และมีเพียง Nginx ที่ Publish Port ออก Host

> [!IMPORTANT]
> ไฟล์ Compose จริงใช้ `8090:80` จึงเปิด Browser ที่ `http://localhost:8090` ส่วน `listen 80` ใน Nginx หมายถึง Port ภายใน Container

> [!TIP]
> เปิด README บน GitHub หรือ Markdown Preview ที่รองรับ Mermaid เพื่อดูแผนภาพ

---

<a id="basics"></a>

## 🧩 ส่วนที่ 1 · Reverse Proxy และ Health Endpoint

### 1. Reverse Proxy คืออะไร?

Reverse Proxy รับ Request จาก Client ก่อน แล้วส่งต่อให้ Backend และนำ Response กลับไปหา Client ตัวอย่างใน Workshop นี้:

```text
Client:   GET http://localhost:8090/api/employees
Nginx:    รับที่ Container Port 80
Upstream: http://api:8080/api/employees
```

`proxy_pass` กำหนด Protocol และ Address ของ Backend ที่ Nginx จะส่ง Request ไป ดู [Nginx proxy_pass](https://nginx.org/en/docs/http/ngx_http_proxy_module.html#proxy_pass)

### 2. ทำไมต้องมี Reverse Proxy?

Nginx เป็นจุดกลางสำหรับ HTTP Routing และต่อยอดไปสู่ TLS Termination, Request Size Limits, Caching หรือ Load Balancing ได้ โดย Backend แต่ละตัวไม่ต้อง Publish Port ให้ Client เข้าถึงโดยตรง

| ตัวอย่างเส้นทางในระบบที่ขยายต่อ | ปลายทาง |
| --- | --- |
| `/api/` | ASP.NET Core API |
| `/` | Frontend เช่น React Static Files |
| HTTPS จาก Browser | Nginx รับ TLS แล้ว Proxy ต่อไป Backend |

Workshop นี้เริ่มจาก HTTP Reverse Proxy หน้า API ก่อน

### 3. ต่อจาก Workshop 12

ใช้แนวคิด API + EF Core + SQL Server จากบทก่อน แล้วเพิ่ม `nginx/default.conf` และปรับ Compose โครงสร้างหลักของโปรเจกต์นี้:

```text
workshop13-nginx_reverse_proxy/
├── Controllers/
│   └── EmployeesController.cs
├── Data/
│   └── AppDbContext.cs
├── Models/
│   └── Employee.cs
├── Migrations/
├── nginx/
│   └── default.conf
├── Program.cs
├── Dockerfile
├── compose.yaml
├── .dockerignore
├── .env.example
└── workshop13-nginx_reverse_proxy.csproj
```

[Dockerfile](Dockerfile) ยังคงใช้ Multi-stage Build ส่วน [ไฟล์โปรเจกต์](workshop13-nginx_reverse_proxy.csproj) และ Namespace ใช้ชื่อของ Workshop 13 แล้ว Database ใน Compose ชื่อ `Workshop13db`

### 4. เพิ่ม Health Endpoint ให้ API

ใน [Program.cs](Program.cs) ลงทะเบียนก่อน `builder.Build()`:

```csharp
builder.Services.AddHealthChecks();
```

แล้ว Map Endpoint หลังสร้าง `app` และก่อน `app.Run()`:

```csharp
app.MapHealthChecks("/health");
```

เมื่อ API เริ่มสำเร็จ `GET /health` จะตอบข้อความ `Healthy` และ HTTP `200 OK`

> [!NOTE]
> `AddHealthChecks()` ในโค้ดนี้ยังไม่ได้ลงทะเบียนการตรวจ Database จึงเป็น Basic Health Probe สำหรับตรวจว่าแอปรับ Request ได้ การตอบ `Healthy` ยังไม่ได้ยืนยันว่า Query SQL Server สำเร็จ ดู [ASP.NET Core Basic health probe](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/health-checks?view=aspnetcore-10.0#basic-health-probe)

Startup ของ API ยังคง Apply Migration ก่อนเริ่มรับ Request เช่นเดียวกับ Workshop 12

---

<a id="nginx-config"></a>

## ⚙️ ส่วนที่ 2 · อ่าน Nginx Config

### 5. สร้าง Nginx Config

Configuration หลักของ [nginx/default.conf](nginx/default.conf):

```nginx
upstream backend_api {
    server api:8080;
}

server {
    listen 80;
    server_name _;

    location / {
        proxy_pass http://backend_api;
        proxy_http_version 1.1;

        proxy_set_header Host $host;
        proxy_set_header X-Real-IP $remote_addr;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
    }
}
```

ไฟล์นี้ถูก Mount เป็น Server Configuration ภายใน Nginx โดยตัวอย่างด้านบนตัด Comment และบรรทัดว่างออกเพื่อให้อ่านลำดับได้ง่าย

### 6. `upstream backend_api`

```nginx
upstream backend_api {
    server api:8080;
}
```

สร้างกลุ่ม Upstream ชื่อ `backend_api` ซึ่งมี API อยู่ที่ `api:8080` ชื่อ `api` มาจาก Service ใน Compose และใช้ Docker DNS บน Network ที่แชร์กัน จึงไม่ต้องเขียน Container IP เอง

ชื่อ Service ยังคงเดิมเมื่อ Recreate Container แม้ IP อาจเปลี่ยน ดู [Networking in Compose](https://docs.docker.com/compose/how-tos/networking/)

### 7. ทำไมไม่ใช้ `localhost:8080`?

| เขียนจากที่ไหน? | `localhost` หมายถึงอะไร? |
| --- | --- |
| Browser บนเครื่อง | เครื่อง Host |
| ภายใน Nginx Container | Nginx Container เอง |
| ภายใน API Container | API Container เอง |

ดังนั้น Nginx ต้องส่งต่อไป `api:8080` เพื่อหา API ผ่าน Network แทนการส่งกลับมาที่ `localhost:8080` ของตัวเอง

### 8. `listen 80`

```nginx
listen 80;
```

Nginx ฟัง Port 80 ภายใน Container ส่วน Compose Map Host Port 8090 มาที่ Port นี้:

```yaml
ports:
  - "8090:80"
```

Browser จึงใช้ `http://localhost:8090` หากเปลี่ยน Mapping เป็น `80:80` จึงจะใช้ `http://localhost` ได้

### 9. `location /`

```nginx
location / {
    proxy_pass http://backend_api;
}
```

ใน Configuration นี้ Request ทุก Path เช่น `/`, `/health`, `/api/employees` และ `/api/employees/1` เข้าสู่ Block นี้เพื่อ Proxy ต่อไปยัง API

การเข้า `/` ไม่ได้ทำให้ API มีหน้า Home โดยอัตโนมัติ หาก Backend ไม่มี Endpoint สำหรับ `/` ก็อาจตอบ `404` ได้

### 10. `proxy_pass`

```nginx
proxy_pass http://backend_api;
```

Nginx ส่ง HTTP Request ไปยังกลุ่ม `backend_api` ที่ประกาศไว้ ซึ่งใน Workshop นี้มี Server เดียวคือ `api:8080`

### 11. Request Path ยังคงเดิม

เมื่อใช้ `location /` ร่วมกับ `proxy_pass http://backend_api;` ที่ไม่มี URI ต่อท้าย Path จะถูกส่งต่อ เช่น:

| Path จาก Client | ปลายทางที่ API ได้รับ |
| --- | --- |
| `/health` | `http://api:8080/health` |
| `/api/employees` | `http://api:8080/api/employees` |
| `/api/employees/1` | `http://api:8080/api/employees/1` |

Controller จึงใช้ Route เดิมจาก Workshop 12 ได้

### 12. `/` หลัง `proxy_pass` สำคัญอย่างไร?

ตัวอย่างเปรียบเทียบสำหรับ Request `/api/employees`:

**ไม่มี URI ต่อท้าย Upstream — คง Prefix `/api/`:**

```nginx
location /api/ {
    proxy_pass http://api:8080;
}
```

**มี URI `/` ต่อท้าย — แทน Prefix ที่ Match ด้วย `/`:**

```nginx
location /api/ {
    proxy_pass http://api:8080/;
}
```

| Configuration | Path ที่ส่งไป Backend |
| --- | --- |
| `proxy_pass http://api:8080;` | `/api/employees` |
| `proxy_pass http://api:8080/;` | `/employees` |

หาก Controller รอ Route `/api/employees` แต่ Nginx ส่ง `/employees` จะได้ `404` แม้ Proxy ติดต่อ API ได้แล้ว ดู [กฎ URI ของ proxy_pass](https://nginx.org/en/docs/http/ngx_http_proxy_module.html#proxy_pass)

### 13. Proxy Headers

| Directive | สิ่งที่ส่งต่อให้ Backend |
| --- | --- |
| `proxy_set_header Host $host;` | ชื่อ Host ที่ Client เรียกเข้ามา |
| `proxy_set_header X-Real-IP $remote_addr;` | IP ของ Peer ที่เชื่อมต่อกับ Nginx |
| `proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;` | Address Chain พร้อมต่อท้าย IP ของ Peer |
| `proxy_set_header X-Forwarded-Proto $scheme;` | Scheme ที่ Nginx รับ เช่น `http` หรือ `https` |

ตัวอย่างนี้ใช้ `$host` ซึ่งไม่คง Host Port 8090 ไว้ หาก Backend สร้าง Absolute URL เช่น `Location` Header หลัง POST ให้ตรวจ Port ของ URL ด้วย การส่ง Host Header เดิมพร้อม Port สามารถพิจารณา `$http_host` ตาม [Nginx proxy_set_header](https://nginx.org/en/docs/http/ngx_http_proxy_module.html#proxy_set_header)

### 14. ASP.NET Core กับ Forwarded Headers

Nginx ส่ง `X-Forwarded-*` แต่ ASP.NET Core ต้องกำหนดเองว่าจะนำข้อมูลจาก Proxy ใดมาใช้ โดยเฉพาะเมื่อ Nginx รับ HTTPS แล้วเชื่อมต่อ Backend ด้วย HTTP

การต่อยอดจะใช้ **Forwarded Headers Middleware** และกำหนด Trusted Proxies / Networks ให้ตรงกับระบบ เพื่อให้ Backend ทราบ Original Scheme หรือ Client Address ดู [Configure ASP.NET Core with proxy servers](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0)

บทนี้ใช้ HTTP และยังไม่ได้ใช้ Client IP / Original HTTPS Scheme ใน Business Logic

---

<a id="compose"></a>

## 📦 ส่วนที่ 3 · Compose, Ports และ Networks

### 15. ปรับ compose.yaml

ไฟล์ [compose.yaml](compose.yaml) มี 3 Services คือ `nginx`, `api` และ `sqlserver`:

```yaml
services:

  nginx:
    image: nginx:alpine
    ports:
      - "8090:80"

    volumes:
      - ./nginx/default.conf:/etc/nginx/conf.d/default.conf:ro

    depends_on:
      - api

    networks:
      - frontend

  api:
    build:
      context: .
    environment:
      ASPNETCORE_ENVIRONMENT: Production

      ConnectionStrings__DefaultConnection: >-
        Server=sqlserver,1433;
        Database=Workshop13db;
        User Id=sa;
        Password=${SQL_SA_PASSWORD};
        Encrypt=True;
        TrustServerCertificate=True

    depends_on:
      sqlserver:
        condition: service_healthy

    networks:
      - frontend
      - backend

  sqlserver:
    image: mcr.microsoft.com/mssql/server:2025-latest

    environment:
       ACCEPT_EULA: "Y"
       MSSQL_SA_PASSWORD: ${SQL_SA_PASSWORD}

    volumes:
      - sqlserver-data:/var/opt/mssql

    networks:
      - backend

    healthcheck:
      test: [
        "CMD-SHELL",
        "/opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P \"$$MSSQL_SA_PASSWORD\" -C -Q \"SELECT 1\" || exit 1"
        ]
      interval: 5s
      timeout: 5s
      retries: 5
      start_period: 20s

volumes:
  sqlserver-data:

networks:
  frontend:
  backend:
    internal: true
```

| Service | หน้าที่ | Dependencies |
| --- | --- | --- |
| `nginx` | รับ HTTP จาก Host แล้ว Proxy ไป API | เริ่มหลัง API Container |
| `api` | ให้บริการ API และ Apply Migration ตอน Startup | รอ SQL Server Healthy |
| `sqlserver` | เก็บ Database ของ Workshop | ใช้ Named Volume |

Connection String และ Password ยังส่งผ่าน Environment Variables เช่นเดียวกับ Workshop 12 ส่วน SQL Server ใช้ `SELECT 1` เป็น Healthcheck

### 16. API ไม่มี `ports:` แล้ว

เมื่อเทียบกับ Workshop 12 ส่วนนี้ถูกเอาออกจาก API:

```yaml
# ตัวอย่าง Mapping ใน Workshop ก่อน
ports:
  - "8080:8080"
```

API ยังคงฟัง Port 8080 ภายใน Container และ Nginx ติดต่อ `api:8080` ผ่าน `frontend` ได้ ส่วน Stack นี้ไม่มี Host Port 8080 สำหรับเข้า API โดยตรง

`EXPOSE 8080` ใน Dockerfile เป็นข้อมูลของ Image จึงไม่ได้ Publish Port ออก Host แทน Compose

### 17. SQL Server ก็ไม่มี `ports:` แล้ว

SQL Server ไม่ได้ Publish Mapping `14330:1433` เหมือน Workshop 12 จึงให้ API ใช้ `sqlserver,1433` ผ่าน `backend`

หากต้องการใช้ SSMS จากเครื่องระหว่างพัฒนา สามารถเพิ่ม Mapping ให้ SQL Server ตามความต้องการได้ ส่วน Configuration ปัจจุบันใช้ Database ผ่าน Network ภายใน Stack

### 18. แยก Network เป็นสองชั้น

| Service | `frontend` | `backend` |
| --- | :---: | :---: |
| `nginx` | ✓ | — |
| `api` | ✓ | ✓ |
| `sqlserver` | — | ✓ |

Nginx กับ API แชร์ Network สำหรับ HTTP ส่วน API กับ SQL Server แชร์ Network สำหรับ Database โดย Nginx กับ SQL Server ไม่ได้มี Network ร่วมกันใน Compose นี้ ดู [Compose custom networks](https://docs.docker.com/compose/how-tos/networking/#specify-custom-networks)

### 19. ทำไม API ต้องอยู่สอง Network?

```yaml
api:
  networks:
    - frontend
    - backend
```

API ต้องรับ Request จาก Nginx และ Query SQL Server จึงเข้าร่วมทั้งสอง Network ส่วน Nginx ใช้ `frontend` และ SQL Server ใช้ `backend` ตามหน้าที่

### 20. `internal: true`

```yaml
networks:
  frontend:
  backend:
    internal: true
```

`backend` เป็น Network ภายในที่ไม่มี External Connectivity ผ่าน Network นั้น ขณะที่ API ยังมี `frontend` อีก Network หนึ่ง จึงไม่ได้หมายความว่า API ทุก Connection ถูกจำกัดให้ใช้ Backend Network เท่านั้น ดู [Compose networks: internal](https://docs.docker.com/reference/compose-file/networks/#internal)

### 21. Bind Mount Nginx Config

```yaml
volumes:
  - ./nginx/default.conf:/etc/nginx/conf.d/default.conf:ro
```

| ส่วนของ Mount | ความหมาย |
| --- | --- |
| `./nginx/default.conf` | ไฟล์บน Host อ้างอิงจากโฟลเดอร์ Compose |
| `/etc/nginx/conf.d/default.conf` | ตำแหน่ง Config ใน Nginx Container |
| `:ro` | Mount แบบ Read-only ภายใน Container |

แก้ Config จากฝั่ง Host ได้ แล้วสั่ง Nginx Reload เพื่อให้ใช้ค่าชุดใหม่ ดู [ขั้นตอน 33](#reload)

---

<a id="testing"></a>

## 🚀 ส่วนที่ 4 · เริ่มระบบและทดสอบ

### 22. Start Stack

หากยังไม่มี `.env` ให้คัดลอกจาก [.env.example](.env.example) แล้วแก้ค่า `SQL_SA_PASSWORD` ให้พร้อมใช้กับ SQL Server:

```powershell
if (-not (Test-Path -LiteralPath .env)) {
    Copy-Item -LiteralPath .env.example -Destination .env
}
```

ตรวจ Configuration โดยไม่แสดงค่าที่ Resolve แล้ว จากนั้นเริ่ม Stack:

```powershell
docker compose config --quiet
docker compose up -d --build
docker compose ps
```

| Service | สิ่งที่ควรเห็น |
| --- | --- |
| `nginx` | Running และ Port Mapping เช่น `0.0.0.0:8090->80/tcp` |
| `api` | Running โดยไม่มี Published Port |
| `sqlserver` | Running / Healthy โดยไม่มี Published Port |

Nginx อาจเริ่มก่อน API พร้อมรับ HTTP ระหว่าง Startup ให้รอสักครู่แล้วทดสอบอีกครั้ง ตาม [ขั้นตอน 30](#readiness)

### 23. ทดสอบ Nginx

เปิด [http://localhost:8090/health](http://localhost:8090/health) หรือใช้ PowerShell:

```powershell
Invoke-RestMethod http://localhost:8090/health
```

คาดหวัง `Healthy` โดย Response มาจาก ASP.NET Core ผ่านเส้นทาง **Browser → Nginx :80 → api:8080 → /health**

ถ้า Endpoint นี้ทำงาน แสดงว่า Request เดินทางผ่าน Reverse Proxy ไปถึง API ได้

### 24. ทดสอบ Employees API

```powershell
Invoke-RestMethod http://localhost:8090/api/employees
```

```mermaid
sequenceDiagram
    participant Client as Browser / Postman
    participant Nginx as Nginx :80
    participant API as API :8080
    participant EF as AppDbContext / EF Core
    participant SQL as SQL Server :1433

    Client->>Nginx: GET localhost:8090/api/employees
    Nginx->>API: GET /api/employees
    API->>EF: Query Employees
    EF->>SQL: SELECT
    SQL-->>EF: Employee Records
    EF-->>API: Employee Entities
    API-->>Nginx: 200 OK + JSON
    Nginx-->>Client: HTTP Response
```

| Method | Endpoint ผ่าน Nginx | ผลลัพธ์หลัก |
| --- | --- | --- |
| GET | `/api/employees` | `200 OK` พร้อมรายการ |
| GET | `/api/employees/{id}` | `200 OK` เมื่อพบ / `404` เมื่อไม่พบ |
| POST | `/api/employees` | `201 Created` |
| PUT | `/api/employees/{id}` | `200 OK` เมื่อแก้ไขสำเร็จ / `404` เมื่อไม่พบ |

ดู [Controllers/EmployeesController.cs](Controllers/EmployeesController.cs) และใช้ [ไฟล์ HTTP Requests](workshop13-nginx_reverse_proxy.http) เพื่อทดสอบด้วย Host Address `http://localhost:8090`

หากเป็น Volume ใหม่ รายการพนักงานอาจเป็น `[]` เพราะ Database ชุดนี้ใช้ `Workshop13db` และ Compose Project ของ Workshop 13 ไม่ได้ใช้ Volume ของ Workshop 12 ร่วมกันโดยอัตโนมัติ

### 25. ลองเข้า API โดยตรง

ทดลอง URL จาก Workshop ก่อน:

```text
http://localhost:8080/api/employees
```

Stack นี้ไม่ได้ Publish API Port 8080 จึงไม่มีเส้นทาง Host Port นี้เข้า API ของ Workshop 13 ให้ใช้ Port 8090 ผ่าน Nginx แทน

หาก URL ที่ Port 8080 ยังตอบอยู่ ให้ดู `docker ps` ว่าเป็น Container หรือ Process อื่น เช่น Workshop 12 ที่ยังทำงานอยู่หรือไม่

### 26. Nginx เข้า API ได้อย่างไร?

ตรวจ DNS ภายใน Nginx Container:

```powershell
docker compose exec nginx getent hosts api
```

หาก Image ที่ใช้ไม่มี `getent` ให้ใช้เครื่องมือ DNS ที่มีใน Image เช่น `nslookup`:

```powershell
docker compose exec nginx nslookup api
```

ทดลองส่ง HTTP จากภายใน Nginx Container ด้วย `wget` ของ Alpine Image:

```powershell
docker compose exec nginx wget -qO- http://api:8080/health
```

คาดหวัง `Healthy` ซึ่งพิสูจน์ว่า Nginx เข้า API ได้ผ่าน Service Name โดยไม่ต้องใช้ Published API Port

> [!NOTE]
> Service Name คงเดิมเมื่อ API ถูก Recreate แต่ IP อาจเปลี่ยน Static Upstream ใน Config นี้ไม่ได้กำหนด Dynamic DNS Re-resolution หาก Nginx ยังชี้ IP เดิมหลัง Recreate ให้ตรวจ DNS แล้ว Validate และ Reload Nginx ดู [Nginx upstream resolve](https://nginx.org/en/docs/http/ngx_http_upstream_module.html#server)

### 27. ดู Nginx Logs

```powershell
docker compose logs nginx
docker compose logs -f nginx
```

Refresh `/api/employees` แล้วสังเกต Access Log เช่น:

```text
"GET /api/employees HTTP/1.1" 200 ...
```

| Log | ใช้ตอบคำถาม |
| --- | --- |
| Nginx Access / Error Logs | Request เข้า Proxy หรือไม่ และติดต่อ Upstream ได้หรือไม่? |
| ASP.NET Core Logs | Request เข้า Application แล้วเกิดอะไรขึ้น? |
| SQL Server Logs | Database เริ่มสำเร็จและทำงานตามปกติหรือไม่? |

```powershell
docker compose logs -f api
docker compose logs sqlserver
```

กด `Ctrl+C` เพื่อออกจากการติดตาม Logs

---

<a id="debugging"></a>

## 🔎 ส่วนที่ 5 · วิเคราะห์ 502 และ Reload Config

### 28. ลองทำให้ API หาย

หยุดเฉพาะ API เพื่อดูผลจาก Reverse Proxy:

```powershell
docker compose stop api
```

เปิด [http://localhost:8090/api/employees](http://localhost:8090/api/employees) คาดหวัง `502 Bad Gateway` เพราะ Nginx ยังรับ Request ได้ แต่ติดต่อ Backend ไม่สำเร็จ

```mermaid
flowchart TB
    client["Client เรียก localhost:8090"] --> nginx["Nginx ยังทำงาน"]
    nginx --> upstream{"ติดต่อ api:8080 ได้หรือไม่?"}
    upstream -->|ได้| response["รับ HTTP Response จาก API"]
    upstream -->|ไม่ได้ เช่น Connection Refused| gateway["Nginx ตอบ 502 Bad Gateway"]
    gateway --> logs["ตรวจ Nginx Error Log<br/>และสถานะ API"]

    classDef failure fill:#fee2e2,stroke:#dc2626,color:#7f1d1d
    class gateway,logs failure
```

```powershell
docker compose ps
docker compose logs nginx
docker compose logs api
```

| สิ่งที่พบ | จุดที่ควรตรวจ |
| --- | --- |
| Browser ต่อ `localhost:8090` ไม่ได้ | Nginx Container และ Host Port Mapping |
| `502` พร้อม Upstream Connection Error | API หยุด, Port ผิด, DNS หรือ Network |
| `404` จาก API | Route / Path ที่ Nginx ส่งไป โดยเฉพาะ URI หลัง `proxy_pass` |

### 29. Start API กลับมา

```powershell
docker compose start api
```

รอ Startup และ Migration เสร็จ แล้วเรียก GET ผ่าน Port 8090 อีกครั้ง ควรกลับมาทำงานได้

ถ้า API กลับมาแล้วแต่ Nginx ยังตอบ `502` ให้ทดสอบ `wget` จาก Nginx ไป `/health` ตรวจ Service DNS และ Reload Config หากต้อง Resolve IP ใหม่ โดยเฉพาะกรณี Recreate API

<a id="readiness"></a>

### 30. `depends_on` ไม่ได้แปลว่า API Ready

Nginx ใช้ Dependency แบบสั้น:

```yaml
depends_on:
  - api
```

Compose จัดลำดับเริ่ม Container แต่ยังไม่ได้รอ ASP.NET Core พร้อมรับ HTTP ขณะที่ API อาจกำลัง Apply Migration

```mermaid
flowchart TB
    sql["SQL Server Healthy"] --> api["เริ่ม API Container"]
    api --> migration["API Initialize + Apply Migration"]
    migration --> ready["API Ready รับ HTTP"]
    api --> nginx["Compose เริ่ม Nginx<br/>ตาม depends_on แบบสั้น"]
    nginx --> early["Request ที่เข้าก่อน API Ready<br/>อาจพบ 502 ชั่วคราว"]
```

| Dependency | สิ่งที่รอใน Compose นี้ |
| --- | --- |
| API → SQL Server | `condition: service_healthy` รอ SQL Healthcheck ผ่าน |
| Nginx → API | รอ Container Start ตามลำดับ ยังไม่ได้ผูก API Healthcheck |

การมี Endpoint `/health` ไม่ได้ทำให้ Docker เรียกตรวจเอง ต้องเพิ่ม API `healthcheck` และกำหนด `service_healthy` ให้ Dependency หากต้องการใช้การรอแบบนั้น ดู [Compose startup order](https://docs.docker.com/compose/how-tos/startup-order/)

### 31. ลองผิด: ใช้ localhost ใน Nginx

แก้ Upstream ใน `nginx/default.conf` ชั่วคราวเป็น:

```nginx
upstream backend_api {
    server localhost:8080;
}
```

ทดสอบและ Reload:

```powershell
docker compose exec nginx nginx -t
docker compose exec nginx nginx -s reload
```

เรียก API ผ่าน Nginx อีกครั้ง ควรเห็น `502` เพราะ Nginx กำลังติดต่อ Port 8080 ของตัวเอง จากนั้นแก้กลับเป็น:

```nginx
upstream backend_api {
    server api:8080;
}
```

Validate และ Reload อีกครั้ง แล้วตรวจว่า API ใช้งานได้เหมือนเดิม

### 32. Validate Nginx Config

```powershell
docker compose exec nginx nginx -t
```

หาก Config ถูกต้อง ควรเห็นข้อความประมาณ:

```text
syntax is ok
test is successful
```

`nginx -t` ตรวจ Syntax และไฟล์ที่ Configuration อ้างอิง โดยไม่ได้ส่ง HTTP ไปทดสอบว่า Backend ตอบได้ ดังนั้น Config ที่ชี้ `localhost:8080` อาจผ่าน Syntax Test แต่ยังเกิด `502` ตอนใช้งานจริง

<a id="reload"></a>

### 33. Reload Nginx โดยไม่ Restart Container

เมื่อแก้ไฟล์ Bind Mount แล้ว ให้ตรวจ Config ก่อนสั่ง Reload:

```powershell
docker compose exec nginx nginx -t
```

เมื่อ Test ผ่าน จึงรัน:

```powershell
docker compose exec nginx nginx -s reload
```

```mermaid
flowchart LR
    edit["แก้ default.conf"] --> test["nginx -t"]
    test --> valid{"Config ผ่าน?"}
    valid -->|ไม่ผ่าน| fix["แก้ตาม Error"]
    fix --> test
    valid -->|ผ่าน| reload["nginx -s reload"]
    reload --> request["ทดสอบ HTTP Request อีกครั้ง"]
```

Reload ให้ Nginx ใช้ Configuration ใหม่ผ่าน Worker ชุดใหม่ โดยไม่ต้องสร้าง Container ใหม่ ดู [Controlling nginx](https://nginx.org/en/docs/control.html)

---

<a id="architecture"></a>

## 🧱 ส่วนที่ 6 · ทบทวน Architecture

### 34. Reverse Proxy ต่างจาก Port Mapping อย่างไร?

| ประเด็น | Docker Port Mapping | Nginx Reverse Proxy |
| --- | --- | --- |
| หน้าที่ | ส่ง Traffic จาก Host Port ไป Container Port | รับ HTTP Request แล้วส่งต่อไป Upstream |
| ตัวอย่างใน Stack นี้ | `8090:80` | `proxy_pass http://backend_api;` |
| เลือก Backend ตาม HTTP Path / Host | ไม่ได้กำหนด HTTP Routing | กำหนดผ่าน Nginx Config ได้ |
| จัดการ HTTP Headers / TLS | ต้องให้ Service ที่รับทำต่อ | ตั้งค่าที่ Nginx ได้ |

สองอย่างทำงานร่วมกัน: Port Mapping พา Request จากเครื่องเข้า Nginx แล้ว Reverse Proxy เลือกว่าจะส่ง HTTP ต่อไปที่ใด

### 35. Architecture ตอนนี้

| เส้นทาง | Workshop 12 | Workshop 13 |
| --- | --- | --- |
| Browser → API | Host `8080` เข้า API โดยตรง | Host `8090` เข้า Nginx แล้ว Proxy ไป API |
| Nginx → API | — | `api:8080` ผ่าน `frontend` |
| API → Database | `sqlserver,1433` | `sqlserver,1433` ผ่าน `backend` |
| SQL Server จาก Host | Publish `14330:1433` | ไม่มี Published SQL Port ใน Compose นี้ |
| ข้อมูล Database | Named Volume | Named Volume ของ Compose Project นี้ |

กลับไปดู [Architecture ด้านบน](#overview) แล้วอธิบายว่าแต่ละลูกศรใช้ Host Port หรือ Container Port และแชร์ Network ใด

### 36. ถ้าในอนาคตมี React

Nginx สามารถแยก `/api/` ไป Backend และให้ Path อื่นเปิด Static Frontend ตัวอย่างสำหรับต่อยอด:

```nginx
location /api/ {
    proxy_pass http://api:8080;
}

location / {
    root /usr/share/nginx/html;
    try_files $uri /index.html;
}
```

ต้องเตรียม React Build Files ในตำแหน่งที่ Nginx อ่านได้ โดย Config ปัจจุบันใน Workshop ยัง Proxy ทุก Path ไป API

---

<a id="challenge"></a>

## 🧪 Mini Challenge 13

1. รัน Stack ด้วย `docker compose up -d --build`
2. เรียก `http://localhost:8090/health` และอธิบายว่า Response มาจาก Service ใด
3. เรียก `http://localhost:8090/api/employees` ให้ได้ JSON
4. ตรวจว่า API และ SQL Server ไม่มี Published Ports ใน `docker compose ps`
5. ติดตาม `docker compose logs -f nginx` แล้ว Refresh Browser
6. ใช้ `docker compose exec nginx nginx -t` ตรวจ Config
7. เปลี่ยน Upstream ชั่วคราวเป็น `localhost:8080` แล้ว Validate และ Reload
8. ใช้ Nginx Error Logs อธิบายสาเหตุของ `502` ที่พบ
9. แก้กลับเป็น `api:8080` แล้ว Validate, Reload และทดสอบ HTTP ซ้ำ
10. ตรวจ Networks ว่า Nginx แชร์ `frontend` กับ API และ SQL Server อยู่เฉพาะ `backend`

ตัวอย่างคำสั่งตรวจ Network โดยใช้ Compose Project Name ตามชื่อโฟลเดอร์:

```powershell
docker network ls
docker network inspect workshop13-nginx_reverse_proxy_frontend
docker network inspect workshop13-nginx_reverse_proxy_backend
```

หากกำหนด Compose Project Name เอง ให้ใช้ชื่อจริงที่เห็นจาก `docker network ls`

### คำถามสำคัญ

**ทำไม Browser ใช้ `api:8080` ไม่ได้ แต่ Nginx ใช้ได้?**

`api` เป็น Service Name ที่ Resolve ผ่าน Docker DNS บน Network ที่แชร์กัน Browser บน Host ไม่ได้ใช้ DNS ภายในนั้น และ API ของ Stack นี้ก็ไม่ได้ Publish Port ออก Host ส่วน Nginx แชร์ `frontend` กับ API จึงติดต่อได้

---

<a id="https"></a>

## 🔐 ต่อยอดเป็น HTTPS/TLS

Workshop นี้ใช้ HTTP เพื่อเรียนรู้ Reverse Proxy ขั้นต่อไปจะให้ Nginx รับ HTTPS และจัดการ Certificate แล้วส่ง HTTP ต่อไป API ภายใน Network ตาม Architecture ที่เลือก

```mermaid
flowchart TB
    browser["Browser"] -->|"HTTP :80"| redirect["Nginx · Redirect ไป HTTPS"]
    redirect -->|"301"| https["HTTPS Request :443"]
    browser -->|"HTTPS :443"| https
    https --> nginx["Nginx<br/>Certificate + Private Key<br/>TLS Termination"]
    nginx -->|"HTTP · api:8080<br/>X-Forwarded-Proto: https"| api["ASP.NET Core<br/>Forwarded Headers จาก Trusted Proxy"]
    api --> sql[("SQL Server")]
```

### ตัวอย่างแนวคิดสำหรับบท TLS

หลังเตรียม Certificate, Domain และ Volume Mount แล้ว Nginx Server Blocks จะมีรูปแบบประมาณนี้:

```nginx
server {
    listen 80;
    server_name example.com;

    return 301 https://$host$request_uri;
}

server {
    listen 443 ssl;
    server_name example.com;

    ssl_certificate     /etc/nginx/certs/fullchain.pem;
    ssl_certificate_key /etc/nginx/certs/privkey.pem;

    location / {
        proxy_pass http://api:8080;
        proxy_set_header Host $host;
        proxy_set_header X-Real-IP $remote_addr;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
    }
}
```

สำหรับการเปิด Port มาตรฐานของบท TLS จะเพิ่ม Mapping เช่น:

```yaml
ports:
  - "80:80"
  - "443:443"
```

ตัวอย่างนี้ต้องทำร่วมกับ Certificate และการตั้งค่า Forwarded Headers ใน API โดย Nginx เป็นจุด TLS Termination ส่วนการเข้ารหัสระหว่าง Proxy กับ API สามารถออกแบบเพิ่มเติมตามระบบที่ Deploy

### ทำไมแยก HTTPS ออกจาก Production Dockerfile?

ทั้งสองหัวข้อมีสิ่งที่ต้องลงมือทำคนละชุด จึงแยกบทเพื่อให้ทดลองและตรวจผลได้ทีละเรื่อง:

| หัวข้อเรียนต่อ | เนื้อหาหลัก |
| --- | --- |
| **HTTPS / TLS with Nginx** | Port 443, Certificate / Private Key, HTTP Redirect, TLS Termination, Trusted Forwarded Headers |
| **Certificate Lifecycle** | Local / Self-signed กับ Production Certificate, Let's Encrypt, Renewal และ Runtime Certificate Mount |
| **Production Dockerfile** | Multi-stage Build, Layer Cache, Image Size, `.dockerignore`, Non-root และ Immutable Image |
| **Health / Resilience** | Readiness, Healthcheck, Restart และการรับมือ Dependency Failure |
| **Operations / Deploy** | Logging, Monitoring, Registry, Ubuntu Server และ CI/CD |

---

<a id="checklist"></a>

## ✅ ตรวจความเข้าใจหลัง Workshop 13

- [ ] อธิบาย Host `8090` → Nginx `80` → API `8080` ได้
- [ ] ใช้ Service Name แทน Container IP ในการเชื่อม Service ได้
- [ ] เข้าใจว่า `localhost` ภายในแต่ละ Container หมายถึง Container นั้น
- [ ] อธิบายหน้าที่ของ `upstream`, `location` และ `proxy_pass` ได้
- [ ] แยกผลของ `proxy_pass` ที่มีและไม่มี URI ต่อท้ายได้
- [ ] แยก Port Mapping ออกจาก HTTP Reverse Proxy ได้
- [ ] อธิบายว่า API ต้องอยู่ทั้ง `frontend` และ `backend` เพราะอะไร
- [ ] ตรวจ Config ด้วย `nginx -t` แล้ว Reload และทดสอบ HTTP ได้
- [ ] ใช้ Logs แยกปัญหา `502` กับ Route ที่ตอบ `404` ได้
- [ ] เข้าใจว่า Basic `/health` กับ Database Healthcheck ตรวจคนละเรื่อง
- [ ] อธิบายว่า Nginx จะทำ TLS Termination และส่ง Forwarded Headers อย่างไรเมื่อต่อยอด HTTPS

> **เส้นทางสำคัญ:** Host → Nginx ใช้ Published Port, Nginx → API และ API → SQL Server ใช้ Docker Network + Service Name

[← Workshop 12 · SQL Server + Compose](../workshop12-api/README.md) · [กลับหน้าหลัก](../README.md) · [กลับสารบัญ](#contents)
