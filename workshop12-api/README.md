# 🐳 Workshop 12 — ASP.NET Core + EF Core + SQL Server + Docker Compose

> เปลี่ยน Employee API จาก **ข้อมูลใน Memory** เป็น **Database จริง** พร้อมเรียนรู้ Migration, Healthcheck และ Named Volume เพื่อให้ข้อมูลอยู่ต่อเมื่อสร้าง Container ใหม่

ต่อจาก [Workshop 11](../workshop11-dotnetapi/README.md) ที่ใช้ `static List<Employee>` รอบนี้เราจะใช้ EF Core ติดต่อ SQL Server และให้ Docker Compose จัดการ API, Database, Network และ Runtime Configuration ร่วมกัน

| ส่วนประกอบ | สิ่งที่ใช้ใน Workshop นี้ |
| --- | --- |
| **API** | ASP.NET Core Controllers บน .NET 10 |
| **Data Access** | EF Core SQL Server Provider `10.0.15` ตามไฟล์โปรเจกต์ |
| **Database** | `mcr.microsoft.com/mssql/server:2025-latest` |
| **Schema** | EF Core Migrations: `InitialCreate` และ `AddEmployeeEmail` |
| **Storage** | Named Volume `sqlserver-data` |
| **การเริ่มระบบ** | รอ SQL Server Healthy → เริ่ม API → Apply Migration |

<a id="contents"></a>

## 📑 สารบัญ

- [เตรียมตัวและภาพรวมระบบ](#overview)
- [ส่วนที่ 1 · API และ EF Core — ขั้นตอน 1–10](#api)
- [ส่วนที่ 2 · Migration และ Startup Scope — ขั้นตอน 11–15](#migrations)
- [ส่วนที่ 3 · Docker Compose และ Configuration — ขั้นตอน 16–25](#compose)
- [ส่วนที่ 4 · เริ่มระบบและตรวจสอบ — ขั้นตอน 26–30](#run)
- [ส่วนที่ 5 · ทดสอบ Persistence — ขั้นตอน 31–33](#persistence)
- [ส่วนที่ 6 · เปลี่ยน Schema และ Deploy — ขั้นตอน 34–38](#deployment)
- [Mini Challenge 12 · PUT และ Change Tracking](#challenge)
- [Checklist และ Workshop ถัดไป](#checklist)

---

<a id="overview"></a>

## 🧭 เตรียมตัวและภาพรวมระบบ

เตรียม Docker ให้ทำงานในโหมด **Linux containers** และ .NET SDK 10 สำหรับขั้นตอนพัฒนาและสร้าง Migration บนเครื่อง คำสั่งฝั่งเครื่องในเอกสารนี้ใช้ **PowerShell**

```powershell
docker version
docker compose version
dotnet --list-sdks
```

### Architecture ที่เราจะได้

```mermaid
flowchart TB
    browser["Browser / Postman<br/>localhost:8080"]
    ssms["SSMS บนเครื่อง<br/>localhost,14330"]

    subgraph network["Docker Compose Network"]
        api["ASP.NET Core API · :8080<br/>Controller → AppDbContext → EF Core"]
        sql[("SQL Server 2025<br/>sqlserver:1433")]
        api -->|"Server=sqlserver,1433"| sql
    end

    browser -->|"8080:8080"| api
    ssms -->|"14330:1433"| sql
    sql -->|"/var/opt/mssql"| volume[("sqlserver-data<br/>Named Volume")]

    classDef application fill:#dbeafe,stroke:#2563eb,color:#1e3a8a
    classDef storage fill:#dcfce7,stroke:#16a34a,color:#14532d
    class api application
    class sql,volume storage
```

**อ่านภาพ:** Browser เรียก API ผ่าน Host Port 8080 ส่วน API ติดต่อฐานข้อมูลผ่านชื่อ Service `sqlserver` ภายใน Docker Network และ SQL Server เก็บไฟล์ข้อมูลไว้ใน Named Volume

> [!TIP]
> เปิด README บน GitHub หรือ Markdown Preview ที่รองรับ Mermaid เพื่อดูแผนภาพ

> [!NOTE]
> โค้ดใน Repository มี `Email`, Migration `AddEmployeeEmail` และ Endpoint `PUT` แล้ว หากใช้โปรเจกต์นี้ให้ศึกษาได้ทันที ส่วนคำสั่งสร้างโปรเจกต์และสร้าง Migration ใช้สำหรับผู้ที่เริ่มทำใหม่ตามบทเรียน

---

<a id="api"></a>

## 🛠️ ส่วนที่ 1 · API และ EF Core

### 1. สร้าง Workshop ใหม่จากของเดิม

**ใช้โปรเจกต์ใน Repository:** เริ่มจากโฟลเดอร์ `docker-workshop` แล้วเข้าโฟลเดอร์นี้:

```powershell
cd workshop12-api
```

**เริ่มทำใหม่:** รันจากโฟลเดอร์ `docker-workshop` ที่ยังไม่มีโฟลเดอร์ชื่อนี้:

```powershell
dotnet new webapi --use-controllers -n workshop12-api -f net10.0
cd workshop12-api
```

ใช้โปรเจกต์ใหม่เพื่อแยกการทดลอง Database ออกจาก Workshop 11 โครงสร้างไฟล์หลัก:

```text
workshop12-api/
├── Controllers/
│   └── EmployeesController.cs
├── Data/
│   └── AppDbContext.cs
├── Models/
│   └── Employee.cs
├── Migrations/
│   ├── ..._InitialCreate.cs
│   ├── ..._AddEmployeeEmail.cs
│   └── AppDbContextModelSnapshot.cs
├── Program.cs
├── Dockerfile
├── compose.yaml
├── .dockerignore
├── .gitignore
├── .env
└── workshop12-api.csproj
```

### 2. ติดตั้ง EF Core สำหรับ .NET 10

ตัวอย่างนี้ระบุ Version ให้ตรงกับ [workshop12-api.csproj](workshop12-api.csproj) เพื่อให้ Provider และ Design Tools อยู่ในชุดเดียวกัน:

```powershell
dotnet add package Microsoft.EntityFrameworkCore.SqlServer --version 10.0.15
dotnet add package Microsoft.EntityFrameworkCore.Design --version 10.0.15
```

หากยังไม่มี `dotnet-ef`:

```powershell
dotnet tool install --global dotnet-ef --version 10.0.15
```

หากติดตั้ง Tool รุ่นเก่ากว่าไว้แล้ว ให้ Update แทน Install:

```powershell
dotnet tool update --global dotnet-ef --version 10.0.15
dotnet ef --version
```

คาดหวัง Tool Version `10.0.15` ผู้ใช้ Repository มี Package References อยู่แล้ว ไม่ต้องเพิ่มซ้ำ

### 3. สร้าง Employee Entity

ตัวอย่างเริ่มต้นก่อนเพิ่ม Email ใน [Models/Employee.cs](Models/Employee.cs):

```csharp
namespace workshop12_api.Models;

public class Employee
{
    public int Id { get; set; }
    public string EmployeeCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;
}
```

| Workshop 11 | Workshop 12 |
| --- | --- |
| เก็บ Employee ใน `List<Employee>` | จัดการ Employee ผ่าน `DbSet<Employee>` |
| ข้อมูลอยู่ใน Memory ของ Process | ข้อมูลบันทึกลงตาราง `Employees` ใน SQL Server |
| Process เริ่มใหม่แล้วข้อมูลหาย | เก็บไฟล์ Database ใน Named Volume |

### 4. สร้าง AppDbContext

ตัวอย่างเริ่มต้นใน [Data/AppDbContext.cs](Data/AppDbContext.cs):

```csharp
using Microsoft.EntityFrameworkCore;
using workshop12_api.Models;

namespace workshop12_api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options) { }

    public DbSet<Employee> Employees => Set<Employee>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Employee>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.EmployeeCode).HasMaxLength(20).IsRequired();
            entity.HasIndex(x => x.EmployeeCode).IsUnique();
            entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
            entity.Property(x => x.Department).HasMaxLength(100).IsRequired();
        });
    }
}
```

| Configuration | ผลต่อ Schema |
| --- | --- |
| `HasKey(x => x.Id)` | กำหนด Primary Key |
| `HasMaxLength(...)` | จำกัดความยาว Column |
| `IsRequired()` | กำหนดให้ Column รับค่า `NULL` ไม่ได้ |
| `HasIndex(...).IsUnique()` | กำหนด Unique Index สำหรับ EmployeeCode |

### 5. DbContext ทำหน้าที่อะไร?

`AppDbContext` เชื่อมการทำงานระหว่าง C# Objects, EF Core และ Database ตัวอย่าง:

```csharp
await db.Employees.ToListAsync();
```

EF Core สร้าง SQL สำหรับอ่านข้อมูล เช่น:

```sql
SELECT [e].[Id], [e].[EmployeeCode], [e].[Name], [e].[Department]
FROM [Employees] AS [e];
```

เมื่อเพิ่ม `Email` ใน Model แล้ว Query Entity จะรวม Column นั้นด้วย

### 6. `DbSet<Employee>` คืออะไร?

```csharp
public DbSet<Employee> Employees => Set<Employee>();
```

`DbSet<Employee>` แทนชุด Entity ที่ EF Core ใช้ Query และติดตามการเปลี่ยนแปลง โดย Model ใน Workshop นี้ Map ไปยังตาราง `Employees` จึงไม่ได้เป็น List ใน Memory แบบ Workshop 11

### 7. Configure EF Core ใน Program.cs

เพิ่มก่อน `builder.Build()`:

```csharp
builder.Services.AddDbContext<AppDbContext>(options =>
{
    var connectionString = builder.Configuration
        .GetConnectionString("DefaultConnection");

    options.UseSqlServer(connectionString, sqlOptions =>
    {
        sqlOptions.EnableRetryOnFailure();
    });
});
```

ใช้ Namespace `Microsoft.EntityFrameworkCore` และ `workshop12_api.Data` ส่วน `EnableRetryOnFailure()` ให้ EF Core Retry เมื่อพบ Transient Failure ที่รองรับ เช่น Connection สะดุดชั่วคราว

### 8. Connection String มาจากไหน?

```csharp
builder.Configuration.GetConnectionString("DefaultConnection");
```

อ่าน Configuration Key `ConnectionStrings:DefaultConnection` ซึ่งกำหนดผ่าน Environment Variable ได้ด้วยชื่อ:

```text
ConnectionStrings__DefaultConnection
```

`__` คือ Underscore สองตัวสำหรับแทนลำดับชั้นใน Configuration ต่อจากแนวคิด Environment Variables ใน Workshop 08

### 9. สร้าง Controller ที่ใช้ Database

ตัวอย่าง GET และ POST จาก [Controllers/EmployeesController.cs](Controllers/EmployeesController.cs):

```csharp
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using workshop12_api.Data;
using workshop12_api.Models;

namespace workshop12_api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class EmployeesController : ControllerBase
{
    private readonly AppDbContext _db;

    public EmployeesController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<Employee>>> GetAll()
    {
        var employees = await _db.Employees
            .AsNoTracking()
            .OrderBy(x => x.Id)
            .ToListAsync();

        return Ok(employees);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<Employee?>> GetById(int id)
    {
        var employee = await _db.Employees.FindAsync(id);

        if (employee is null)
        {
            return NotFound();
        }

        return Ok(employee);
    }

    [HttpPost]
    public async Task<ActionResult<Employee>> Post([FromBody] Employee employee)
    {
        _db.Employees.Add(employee);
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetById), new { id = employee.Id }, employee);
    }
}
```

ASP.NET Core ใช้ Dependency Injection ส่ง `AppDbContext` เข้า Constructor จากนั้น Controller ใช้ Context อ่านหรือบันทึกข้อมูล ส่วน `PUT` ดูใน [Mini Challenge](#challenge)

### 10. ทำไม GET ใช้ `AsNoTracking()`?

`GetAll()` อ่านข้อมูลอย่างเดียว จึงใช้ `AsNoTracking()` เพื่อไม่ให้ EF Core เก็บ Entity เหล่านี้ใน Change Tracker สำหรับการแก้ไข

| การทำงานในโค้ดนี้ | การติดตาม Entity |
| --- | --- |
| GET ทั้งหมดผ่าน `AsNoTracking()` | ไม่ Track ผลลัพธ์ Query |
| GET ตาม Id ผ่าน `FindAsync()` | Track Entity ที่อ่านมา |
| POST ผ่าน `Add()` | Track Entity เพื่อบันทึก INSERT |
| PUT ผ่าน Query ปกติ | Track Entity เพื่อบันทึก UPDATE |

---

<a id="migrations"></a>

## 🧬 ส่วนที่ 2 · Migration และ Startup Scope

### 11. Migration คืออะไร?

Migration บันทึกการเปลี่ยนแปลง Schema ตาม Model ของ EF Core โดยเปรียบเทียบ Model ปัจจุบันกับ Model Snapshot แล้วสร้างคำสั่งปรับ Database เช่น Create Table หรือ Add Column

| สิ่งที่เปลี่ยน | ตัวอย่าง |
| --- | --- |
| **Model** | เพิ่ม Property `Email` ใน C# |
| **Migration** | เก็บคำสั่งเพิ่ม Column และวิธีย้อนกลับ |
| **Database Schema** | ตาราง `Employees` มี Column ใหม่ |
| **Database Records** | ข้อมูล James / Kevin ที่เพิ่มผ่าน API |

Migration ของโปรเจกต์นี้สร้างโครงสร้างตาราง โดยไม่ได้ Seed พนักงานตัวอย่างให้

### 12. สร้าง Migration

สำหรับผู้เริ่มทำใหม่ หลังตั้งค่า Model และ DbContext แล้ว:

```powershell
dotnet ef migrations add InitialCreate
```

ขั้นตอนนี้วิเคราะห์ Model และสร้างไฟล์ ไม่ต้องมี SQL Server ที่กำลังรัน แต่ Design-time DbContext ต้องสร้างได้และมี Configuration ที่จำเป็นครบ

```text
Migrations/
├── ..._InitialCreate.cs
├── ..._InitialCreate.Designer.cs
└── AppDbContextModelSnapshot.cs
```

เปิด [InitialCreate](Migrations/20261201083603_InitialCreate.cs) เพื่อดู `CreateTable`, Primary Key และ Unique Index ของ EmployeeCode

> [!NOTE]
> Repository มี `InitialCreate` และ `AddEmployeeEmail` แล้ว จึงไม่ต้องสร้าง Migration ชื่อเดิมซ้ำ เมื่อต้องการเพิ่ม Schema ใหม่ ให้แก้ Model แล้วตั้งชื่อ Migration ใหม่ตามการเปลี่ยนแปลง

### 13. Apply Migration เมื่อไร?

Workshop นี้ให้ API Apply Migration ตอน Startup หลัง `builder.Build()` และก่อนเริ่มรับ Request:

```csharp
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.Migrate();
}
```

EF Core ตรวจ Migration History แล้ว Apply เฉพาะ Migration ที่ยังไม่มีใน Database เมื่อเริ่ม Process ใหม่จึงไม่สร้างตารางเดิมซ้ำ ดู [Applying Migrations](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/applying#apply-migrations-at-runtime)

### 14. ทำไมต้อง CreateScope()?

`AddDbContext<AppDbContext>()` ลงทะเบียน Context แบบ Scoped โดยค่าเริ่มต้น แต่ Startup Code ยังไม่ได้อยู่ใน HTTP Request Scope จึงต้องสร้าง Scope ชั่วคราวเพื่อ Resolve Context

เมื่อจบ `using` Block Scope และ Context ที่อยู่ใน Scope จะถูก Dispose ตาม Lifecycle

### 15. Program.cs ตอนนี้

โค้ดหลักที่เชื่อม EF Core, SQL Server และ Startup Migration ใน [Program.cs](Program.cs):

```csharp
using Microsoft.EntityFrameworkCore;
using workshop12_api.Data;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(options =>
{
    var connectionString = builder.Configuration
        .GetConnectionString("DefaultConnection");

    options.UseSqlServer(connectionString, sqlOptions =>
    {
        sqlOptions.EnableRetryOnFailure();
    });
});

builder.Services.AddControllers();
builder.Services.AddOpenApi();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.Migrate();
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.UseAuthorization();
app.MapControllers();
app.Run();
```

---

<a id="compose"></a>

## 📦 ส่วนที่ 3 · Docker Compose และ Configuration

### 16. Dockerfile

ใช้ Multi-stage Build เหมือน Workshop 11 โดยชื่อไฟล์ต้องตรงกับโปรเจกต์:

```dockerfile
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["workshop12-api.csproj", "./"]
RUN dotnet restore "workshop12-api.csproj"

COPY . .
RUN dotnet publish "workshop12-api.csproj" \
    -c Release \
    -o /app/publish \
    --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

COPY --from=build /app/publish .
EXPOSE 8080
ENTRYPOINT ["dotnet", "workshop12-api.dll"]
```

Migration Code ถูก Compile ไปกับ Application ระหว่าง Publish จึงไม่ต้องติดตั้ง `dotnet-ef` ใน Runtime Container เพื่อเรียก `Database.Migrate()` ดูไฟล์จริงที่ [Dockerfile](Dockerfile)

### 17. .dockerignore

ไฟล์ [.dockerignore](.dockerignore):

```dockerignore
bin/
obj/
.vs/
.vscode/
.git
.env
```

ตัด Build Artifacts จากเครื่องและ `.env` ออกจาก Build Context เพื่อให้ Password ไม่ถูก Copy เข้า Image

### 18. สร้าง .env

สร้าง `.env` ในโฟลเดอร์เดียวกับ `compose.yaml` ตัวอย่างสำหรับฝึกบนเครื่อง:

```dotenv
SQL_SA_PASSWORD=DockerWorkshop!2026
```

ใช้ Password ที่ผ่าน SQL Server Password Policy: อย่างน้อย 8 ตัวอักษร และมีอักขระอย่างน้อย 3 กลุ่มจากตัวพิมพ์ใหญ่, ตัวพิมพ์เล็ก, ตัวเลข และสัญลักษณ์ ดู [SQL Server Container Quickstart](https://learn.microsoft.com/en-us/sql/linux/install-upgrade/quickstart-install-docker?view=sql-server-ver17&tabs=cli)

ใน [.gitignore](.gitignore) มี `.env` เพื่อกันไฟล์นี้ออกจาก Git ด้วย ส่วน Image ใช้ตัวแปร `MSSQL_SA_PASSWORD` แทนชื่อเก่า `SA_PASSWORD`

### 19. สร้าง compose.yaml

ไฟล์ [compose.yaml](compose.yaml) รวม API, SQL Server, Port Mapping, Healthcheck และ Named Volume:

```yaml
services:
  api:
    build:
      context: .

    environment:
      ASPNETCORE_ENVIRONMENT: Production
      ConnectionStrings__DefaultConnection: >-
        Server=sqlserver,1433;
        Database=Workshop12Db;
        User Id=sa;
        Password=${SQL_SA_PASSWORD};
        Encrypt=True;
        TrustServerCertificate=True

    ports:
      - "8080:8080"

    depends_on:
      sqlserver:
        condition: service_healthy


  sqlserver:
    image: mcr.microsoft.com/mssql/server:2025-latest

    environment:
      ACCEPT_EULA: "Y"
      MSSQL_SA_PASSWORD: ${SQL_SA_PASSWORD}

    ports:
      - "14330:1433"

    volumes:
      - sqlserver-data:/var/opt/mssql

    healthcheck:
      test:
        [
          "CMD-SHELL",
          "/opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P \"$$MSSQL_SA_PASSWORD\" -C -Q \"SELECT 1\" || exit 1"
        ]
      interval: 5s
      timeout: 5s
      retries: 12
      start_period: 20s


volumes:
  sqlserver-data:
```

`api` Build จากโปรเจกต์ปัจจุบัน ส่วน `sqlserver` ใช้ SQL Server 2025 Image โดย Compose อ่าน `${SQL_SA_PASSWORD}` จาก Environment / `.env` แล้วส่งให้ทั้งสอง Services

### 20. แกะ Connection String

| ส่วนของ Connection String | ความหมาย |
| --- | --- |
| `Server=sqlserver,1433` | ชื่อ Service และ Port ภายใน Docker Network |
| `Database=Workshop12Db` | Database ของ Workshop |
| `User Id=sa` | Login สำหรับทดลองใน Workshop |
| `Password=${SQL_SA_PASSWORD}` | รับค่าที่ Compose Resolve ก่อนสร้าง Container |
| `Encrypt=True` | ใช้การเข้ารหัส Connection |
| `TrustServerCertificate=True` | Trust Certificate ของ Server สำหรับการทดลองนี้ |

> [!IMPORTANT]
> API ใน Container เชื่อม Database ด้วย `sqlserver,1433` เพราะ Docker DNS Resolve ชื่อ Service ให้ ส่วน `localhost` ภายใน API Container หมายถึง API Container เอง

### 21. แล้ว localhost:14330 ใช้ที่ไหน?

```mermaid
flowchart LR
    ssms["SSMS บนเครื่อง<br/>Server: localhost,14330"]
    api["API Container<br/>Server: sqlserver,1433"]
    sql[("SQL Server Container<br/>Port 1433")]

    ssms -->|"Host Port 14330 → Container Port 1433"| sql
    api -->|"Compose Network · Service DNS"| sql
```

| ผู้เชื่อมต่อ | Address ที่ใช้ | ต้องผ่าน Host Port หรือไม่? |
| --- | --- | --- |
| API Container | `sqlserver,1433` | ไม่ต้อง |
| SSMS บน Windows | `localhost,14330` | ใช่ ผ่าน `14330:1433` |
| sqlcmd ภายใน SQL Container | `localhost` | ไม่ต้อง |

หากมีเฉพาะ API ใน Network ที่ต้องเข้า Database ก็สามารถออกแบบให้ไม่ Publish SQL Server Port ออก Host ได้

### 22. Named Volume

```yaml
volumes:
  - sqlserver-data:/var/opt/mssql
```

Mount Named Volume เข้ากับ `/var/opt/mssql` ซึ่งเป็นตำแหน่งเก็บไฟล์ SQL Server ใน Container ข้อมูลจึงแยกจาก Lifecycle ของ Container

ใน Compose Project นี้ชื่อ Volume จริงมักเป็น `workshop12-api_sqlserver-data` โดย Prefix ขึ้นกับ Compose Project Name ตรวจได้ด้วย `docker volume ls`

### 23. Healthcheck ทำอะไร?

สถานะ Container เป็น **Running** อาจเกิดก่อน SQL Server Engine พร้อมรับ Query จึงใช้ `sqlcmd` ทดสอบ `SELECT 1` และให้ API รอ `service_healthy`

```mermaid
flowchart TB
    sql["เริ่ม SQL Server Container"] --> init["SQL Server Initialize"]
    init --> health["Healthcheck · SELECT 1"]
    health --> ready{"Query สำเร็จ?"}
    ready -->|ยังไม่สำเร็จ และยังมี Retry| health
    ready -->|สำเร็จ| healthy["สถานะ healthy"]
    healthy --> api["Compose เริ่ม API"]
    api --> scope["CreateScope → AppDbContext"]
    scope --> migrate["Database.Migrate"]
    migrate --> serve["API เริ่มรับ Requests"]

    classDef readyState fill:#dcfce7,stroke:#16a34a,color:#14532d
    class healthy,serve readyState
```

| ค่าใน Healthcheck | ความหมาย |
| --- | --- |
| `interval: 5s` | ช่วงเวลาระหว่างการตรวจ |
| `timeout: 5s` | เวลาสูงสุดต่อการตรวจหนึ่งครั้ง |
| `retries: 12` | จำนวนครั้งที่ล้มเหลวต่อเนื่องก่อนเป็น Unhealthy |
| `start_period: 20s` | ช่วงเริ่มต้นที่ความล้มเหลวยังไม่นับเข้า Retry Limit |

`/opt/mssql-tools18/bin/sqlcmd` เป็น Path ที่ใช้ใน Image นี้ ส่วน `-C` ให้ Trust Server Certificate ดู [SQL Server Container Quickstart](https://learn.microsoft.com/en-us/sql/linux/install-upgrade/quickstart-install-docker?view=sql-server-ver17&tabs=cli)

Compose รอ Healthcheck ผ่านก่อนเริ่ม Service ที่กำหนด `service_healthy` ตาม [Control startup order](https://docs.docker.com/compose/how-tos/startup-order/)

### 24. ทำไมใน Compose ใช้ `$$MSSQL_SA_PASSWORD`?

| รูปแบบ | ใครเป็นผู้ประเมินค่า? |
| --- | --- |
| `${SQL_SA_PASSWORD}` | Compose อ่านค่าจาก Environment / `.env` บนเครื่อง |
| `$$MSSQL_SA_PASSWORD` | Compose ส่ง `$MSSQL_SA_PASSWORD` ต่อให้ Shell ภายใน Container ประเมิน |

Healthcheck จึงใช้ `$$` เพื่อเลื่อนการอ่าน Password ไปทำภายใน SQL Server Container ดู [Compose Interpolation](https://docs.docker.com/reference/compose-file/interpolation/)

### 25. ตรวจ Compose ก่อน Run

ตรวจ Configuration โดยไม่แสดงค่าที่ Resolve แล้ว:

```powershell
docker compose config --quiet
```

หากต้องการดู Configuration ทั้งหมด ใช้ `docker compose config` แต่ Output อาจมี Password ที่มาจาก `.env` จึงไม่ควรนำ Output นั้นไปเผยแพร่

---

<a id="run"></a>

## 🚀 ส่วนที่ 4 · เริ่มระบบและตรวจสอบ

### 26. Start ระบบ

หลังสร้าง `.env` แล้ว รันจากโฟลเดอร์ `workshop12-api` ครั้งแรกให้ดู Logs ใน Terminal:

```powershell
docker compose up --build
```

สังเกต SQL Server เริ่มทำงาน → Healthcheck ผ่าน → API เริ่มและ Apply Migration จากนั้นกด `Ctrl+C` แล้วเริ่มแบบ Background:

```powershell
docker compose up -d
docker compose ps
```

| Service | สถานะที่คาดหวัง |
| --- | --- |
| `api` | Up / Running หลัง Startup Migration สำเร็จ |
| `sqlserver` | Up / Running พร้อมสถานะ Healthy |

### 27. ทดสอบ API

เมื่อใช้ Volume ใหม่ที่ยังไม่มีพนักงาน GET ครั้งแรกควรได้ `[]`:

```powershell
Invoke-RestMethod http://localhost:8080/api/employees
```

เพิ่ม James และ Kevin โดยใช้ EmployeeCode ที่ยังไม่มีใน Database:

```powershell
$james = @{
    employeeCode = "260001"
    name = "James"
    department = "IT"
} | ConvertTo-Json

Invoke-RestMethod -Method Post -Uri http://localhost:8080/api/employees -ContentType "application/json" -Body $james

$kevin = @{
    employeeCode = "260002"
    name = "Kevin"
    department = "Engineering"
} | ConvertTo-Json

Invoke-RestMethod -Method Post -Uri http://localhost:8080/api/employees -ContentType "application/json" -Body $kevin
Invoke-RestMethod http://localhost:8080/api/employees
```

POST ควรตอบ `201 Created` และ GET คืนข้อมูลจาก SQL Server จริง หากใช้ Model ปัจจุบันที่มี Email แล้ว Response จะมี `email: null` เมื่อยังไม่ได้กำหนด

| Method | Endpoint | ผลลัพธ์หลัก |
| --- | --- | --- |
| GET | `/api/employees` | `200 OK` พร้อมรายการ |
| GET | `/api/employees/{id}` | `200 OK` เมื่อพบ / `404 Not Found` เมื่อไม่พบ |
| POST | `/api/employees` | `201 Created` พร้อม `Location` Header |
| PUT | `/api/employees/{id}` | `200 OK` เมื่อ Update สำเร็จ / `404` เมื่อไม่พบ |

ใช้ [workshop12-api.http](workshop12-api.http) สำหรับส่ง Requests ได้เช่นกัน โดยเปลี่ยน Id ให้ตรงกับข้อมูลที่สร้างจริง

### 28. ดู SQL Server ผ่าน SSMS

| ช่องใน SSMS | ค่าที่ใช้ |
| --- | --- |
| Server name | `localhost,14330` |
| Authentication | SQL Server Authentication |
| Login | `sa` |
| Password | ค่า `SQL_SA_PASSWORD` ที่ตั้งใน `.env` |

สำหรับการเชื่อมต่อ Local Container นี้ ให้เลือก Trust Server Certificate หาก SSMS ต้องการตรวจ Certificate

```text
Databases
└── Workshop12Db
    └── Tables
        ├── dbo.Employees
        └── dbo.__EFMigrationsHistory
```

`__EFMigrationsHistory` เก็บ Migration ที่ Apply แล้ว EF Core จึงทราบว่าต้องปรับ Schema ส่วนใดเพิ่มเมื่อ API เริ่มใหม่

### 29. ดู Logs

```powershell
docker compose logs api
docker compose logs sqlserver
docker compose logs -f api
```

หาก API ต่อ Database ไม่ได้ ให้ตรวจตามลำดับ:

1. `docker compose ps` — SQL Server เป็น Healthy หรือยัง?
2. `docker compose logs sqlserver` — Database เริ่มสำเร็จหรือมี Password / Startup Error?
3. `docker compose logs api` — ล้มเหลวตอน Connection, Migration หรือ Query?
4. ตรวจชื่อ Server, Database และ Environment Variables ให้ตรงกับ Compose

### 30. เข้า SQL Server Container

จาก PowerShell:

```powershell
docker compose exec sqlserver bash
```

จากนั้นรัน **ภายใน Linux Container**:

```bash
/opt/mssql-tools18/bin/sqlcmd \
  -S localhost \
  -U sa \
  -P "$MSSQL_SA_PASSWORD" \
  -C
```

เมื่อเห็น Prompt `1>` ให้ทดลอง SQL โดย `GO` ใช้ส่ง Batch:

```sql
SELECT name FROM sys.databases;
GO

USE Workshop12Db;
GO

SELECT * FROM Employees;
GO
```

พิมพ์ `QUIT` เพื่อออกจาก sqlcmd แล้ว `exit` เพื่อกลับ PowerShell

---

<a id="persistence"></a>

## 💾 ส่วนที่ 5 · ทดสอบ Persistence

### 31. ลบและสร้าง Containers ใหม่โดยเก็บข้อมูล

หลังเพิ่ม James และ Kevin แล้ว:

```powershell
docker compose down
docker volume ls
docker compose up -d
```

รอให้ API พร้อม แล้ว GET อีกครั้ง:

```powershell
Invoke-RestMethod http://localhost:8080/api/employees
```

ข้อมูลเดิมต้องยังอยู่ เพราะ `down` ลบ Containers และ Network ของ Compose แต่ยังเก็บ Named Volume ไว้ เมื่อ `up` อีกครั้ง SQL Server Container ใหม่จะ Mount Volume เดิม

```mermaid
flowchart TB
    data["SQL Server มี James และ Kevin<br/>เก็บใน sqlserver-data"]
    data --> down["docker compose down"]
    data --> downVolumes["docker compose down -v"]

    down --> keep["Containers ถูกลบ<br/>Named Volume ยังอยู่"]
    keep --> mount["up → Mount Volume เดิม"]
    mount --> retained["GET ยังพบ James และ Kevin"]

    downVolumes --> remove["Containers และ Named Volume ถูกลบ"]
    remove --> fresh["up → Volume ใหม่ + Apply Migrations"]
    fresh --> empty["Schema กลับมา<br/>ข้อมูลพนักงานเดิมไม่กลับมา"]

    classDef persisted fill:#dcfce7,stroke:#16a34a,color:#14532d
    classDef removed fill:#fee2e2,stroke:#dc2626,color:#7f1d1d
    class keep,mount,retained persisted
    class remove,fresh,empty removed
```

### 32. หยุดแล้วเริ่มเฉพาะ SQL Server

```powershell
docker compose stop sqlserver
```

ขณะ Database หยุด API Query อาจล้มเหลวหลัง Retry แล้ว ทดลองเริ่ม Database อีกครั้ง:

```powershell
docker compose start sqlserver
docker compose ps
```

รอ SQL Server Healthy แล้ว Query ใหม่ ข้อมูลยังอยู่เพราะไม่ได้ลบ Volume

`depends_on` ช่วยเรื่องลำดับเริ่มต้น ส่วนกรณี Database หยุดระหว่างที่ระบบทำงาน แอปยังต้องรับมือ Connection Failure เอง

### 33. แล้วถ้า `down -v`?

> [!WARNING]
> คำสั่งด้านล่างลบ Named Volume ของ Workshop นี้ด้วย ข้อมูลพนักงานที่เพิ่มไว้จะหาย ใช้เมื่อพร้อมทดลองเริ่ม Database ใหม่

```powershell
docker compose down -v
docker compose up -d
```

API จะ Apply Migrations เพื่อสร้าง `Workshop12Db`, `Employees` และ `__EFMigrationsHistory` ใหม่ แต่ Records ของ James / Kevin ไม่ได้เป็นส่วนหนึ่งของ Migration จึงไม่กลับมา

| คำสั่ง | Containers | Network ของ Compose | Named Volume | ข้อมูลหลัง Up ใหม่ |
| --- | --- | --- | --- | --- |
| `docker compose stop` | หยุดไว้ | ยังอยู่ | ยังอยู่ | ยังอยู่ |
| `docker compose down` | ลบ | ลบ | ยังอยู่ | ยังอยู่ |
| `docker compose down -v` | ลบ | ลบ | ลบ | Records เดิมหาย |

ตารางนี้อ้างอิง Named Volume ที่ประกาศใน Compose ของ Workshop นี้ ดู [docker compose down](https://docs.docker.com/reference/cli/docker/compose/down/)

---

<a id="deployment"></a>

## 🔄 ส่วนที่ 6 · เปลี่ยน Schema และ Deploy

### 34. เพิ่ม Property แล้วสร้าง Migration ที่สอง

สำหรับผู้ที่เริ่มทำจาก Model ที่ยังไม่มี Email ให้เพิ่มใน `Employee`:

```csharp
public string? Email { get; set; }
```

เพิ่ม Model Configuration ใน `OnModelCreating()`:

```csharp
entity.Property(x => x.Email).HasMaxLength(200);
```

แล้วสร้าง Migration:

```powershell
dotnet ef migrations add AddEmployeeEmail
```

Repository มีขั้นตอนนี้แล้ว ดู [AddEmployeeEmail](Migrations/20261202082040_AddEmployeeEmail.cs) ซึ่งเพิ่ม Column `Email` แบบ Nullable โดยไม่ต้องสร้างตารางใหม่

> [!NOTE]
> หากเพิ่งทดลอง `down -v` ให้เพิ่ม James / Kevin กลับมาก่อนทดสอบการรักษาข้อมูล เพื่อให้มี Records เดิมสำหรับเปรียบเทียบ ส่วนผู้ใช้ Repository ที่มี Migration ทั้งสองชุดแล้ว ไม่ต้องสร้างชื่อเดิมซ้ำ

### 35. Build API ใหม่

หลังเพิ่ม Migration ใหม่ใน Source Code ให้ Build Image และสร้าง API Container ใหม่:

```powershell
docker compose up -d --build
```

ตอน API เริ่ม `Database.Migrate()` จะอ่าน History และ Apply เฉพาะ Migration ที่ยังขาด เช่น:

| Migration | ก่อนเริ่ม API เวอร์ชันใหม่ | การทำงาน |
| --- | --- | --- |
| `InitialCreate` | Apply แล้ว | ข้าม |
| `AddEmployeeEmail` | ยังไม่ Apply | เพิ่ม Column `Email` |

ถ้าเป็นการเพิ่ม Nullable Column ตามตัวอย่างนี้ ข้อมูลพนักงานเดิมยังอยู่ และค่า Email เดิมเริ่มเป็น `NULL`

### 36. Flow ตอน Deploy Version ใหม่

```mermaid
flowchart TB
    model["แก้ Employee Model<br/>เพิ่ม Email"] --> migration["dotnet ef migrations add<br/>AddEmployeeEmail"]
    migration --> build["docker compose up -d --build"]
    build --> image["API Image ใหม่<br/>รวม Migration Code"]
    image --> start["API Container เริ่มทำงาน"]
    start --> migrate["Database.Migrate<br/>Apply เฉพาะ Migration ที่ขาด"]
    migrate --> schema["Schema มี Column Email"]
    volume[("sqlserver-data เดิม<br/>ยังเก็บ Records เดิม")]
    volume --> schema
    schema --> result["Query ข้อมูลเดิมได้<br/>พร้อม Schema ใหม่"]
```

**อ่านภาพ:** Migration จัดการ Version ของ Schema ส่วน Volume เก็บไฟล์ Database การ Rebuild API จึงไม่จำเป็นต้องลบข้อมูลเพื่อเปลี่ยนโครงสร้าง

### 37. Auto Migration ใน Production

Workshop ใช้ `Database.Migrate()` ตอน Startup เพื่อให้เห็น Lifecycle ชัด ในระบบ Production ต้องพิจารณาการ Review Schema Change, Deployment Order และสิทธิ์ของ Application โดยเฉพาะเมื่อมีหลาย Replicas

EF Core รุ่นใหม่มี Migration Locking แต่ยังต้องเลือกวิธี Deploy ให้เหมาะกับระบบ เช่นแยก Migration Bundle หรือ SQL Script เป็น Deployment Step แล้วจึงเริ่ม / Update Application ดู [Applying Migrations](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/applying)

### 38. ทำไมใช้ sa ใน Workshop?

ใช้ `sa` เพื่อให้การตั้งค่าทดลองง่าย ส่วนระบบจริงควรใช้ Login / User เฉพาะ Application และให้สิทธิ์ตามงานที่ต้องทำ โดยแยกสิทธิ์อ่านเขียนข้อมูลออกจากสิทธิ์เปลี่ยน Schema เมื่อต้องการแยก Deployment Migration

แนวคิดนี้คือ **Principle of Least Privilege** ซึ่งจะต่อยอดใน Security Workshop

---

<a id="challenge"></a>

## 🧪 Mini Challenge 12 · PUT และ Change Tracking

เพิ่ม `PUT /api/employees/{id}` เพื่อแก้ไขข้อมูลใน Database จริง หากใช้ Repository นี้ Endpoint มีแล้ว ให้ทดลองและไล่อธิบายโค้ดใน Controller

Request Body:

```json
{
  "employeeCode": "260001",
  "name": "James Updated",
  "department": "IT",
  "email": "james@example.com"
}
```

แกนหลักของ Action:

```csharp
var employee = await _db.Employees
    .FirstOrDefaultAsync(x => x.Id == id);

if (employee is null)
{
    return NotFound();
}

employee.EmployeeCode = request.EmployeeCode;
employee.Name = request.Name;
employee.Department = request.Department;
employee.Email = request.Email;

await _db.SaveChangesAsync();
return Ok(employee);
```

```mermaid
flowchart LR
    query["Query Employee<br/>ด้วย DbContext"] --> tracked["Entity ถูก Track"]
    tracked --> edit["แก้ Name / Email"]
    edit --> save["SaveChangesAsync"]
    save --> sql["EF Core ตรวจการเปลี่ยนแปลง<br/>และส่ง UPDATE"]
```

ไม่ต้องเรียก `_db.Employees.Update(employee)` เพิ่มในกรณีนี้ เพราะ Entity ที่ Query ผ่าน Context เดิมถูก Track อยู่แล้ว ซึ่งต่างจาก Query แบบ `AsNoTracking()`

### ภารกิจทดสอบ

1. สร้าง Employee แล้วเก็บ Id จาก Response
2. PUT ด้วย Id นั้นให้ Name และ Email เปลี่ยน
3. GET ตาม Id เพื่อตรวจค่าที่แก้ไข
4. PUT ด้วย Id ที่ไม่มีอยู่จริง ต้องได้ `404 Not Found`
5. ใช้ `down` แล้ว `up -d` รอ API พร้อม และตรวจว่าข้อมูลที่แก้ยังอยู่
6. เมื่อต้องการทดลองเริ่มใหม่ ใช้ `down -v` แล้ว `up -d` ตรวจว่า Schema กลับมาแต่ Records เดิมหาย

ตัวอย่าง PowerShell โดยเปลี่ยน Id ให้ตรงกับข้อมูลจริง:

```powershell
$employeeId = 1
$body = @{
    employeeCode = "260001"
    name = "James Updated"
    department = "IT"
    email = "james@example.com"
} | ConvertTo-Json

Invoke-RestMethod -Method Put -Uri "http://localhost:8080/api/employees/$employeeId" -ContentType "application/json" -Body $body
Invoke-RestMethod "http://localhost:8080/api/employees/$employeeId"
```

---

<a id="checklist"></a>

## ✅ ตรวจความเข้าใจหลัง Workshop 12

- [ ] อธิบายการเปลี่ยนจาก Static List เป็น EF Core / SQL Server ได้
- [ ] แยก Entity, DbContext, Migration และ Database Records ได้
- [ ] เข้าใจว่า Startup Migration ใช้ DI Scope และ Apply เฉพาะรายการที่ยังขาด
- [ ] ใช้ Connection String ผ่าน `ConnectionStrings__DefaultConnection` ได้
- [ ] แยก `sqlserver,1433` ใน Docker Network ออกจาก `localhost,14330` บนเครื่องได้
- [ ] อธิบายว่า Running ต่างจาก Healthy อย่างไร และทำไม API ต้องรอ Database
- [ ] อ่าน Logs และตรวจข้อมูลด้วย SSMS หรือ sqlcmd ได้
- [ ] ยืนยันว่าข้อมูลยังอยู่หลัง `docker compose down` แล้ว Up ใหม่
- [ ] อธิบายว่าทำไม `down -v` ทำให้ Records หาย แต่ Migration สร้าง Schema กลับมาได้
- [ ] เพิ่ม Property ผ่าน Migration โดยรักษาข้อมูลเดิมได้ในตัวอย่างนี้
- [ ] อธิบายว่า Change Tracking ทำให้ PUT บันทึกการแก้ไขได้อย่างไร

| คำสำคัญ | หน้าที่ |
| --- | --- |
| `ConnectionStrings__DefaultConnection` | Runtime Configuration ของ API |
| Migration | Version และการเปลี่ยนแปลง Schema |
| `sqlserver-data` | เก็บไฟล์ Database ต่อเนื่องข้ามการสร้าง Container ใหม่ |
| Healthcheck | ตรวจความพร้อมของ SQL Server ก่อนเริ่ม API |
| `down` / `down -v` | เก็บ / ลบ Named Volume ตามลำดับ |

### ⏭️ Workshop 13 — Nginx Reverse Proxy

ต่อยอดเป็น **Browser → Nginx :80 → ASP.NET Core :8080** ผ่าน Docker Network แล้วเรียนรู้ Reverse Proxy, `proxy_pass` และการให้ Nginx เป็นทางเข้าของระบบ

[← Workshop 11 · Multi-stage Build](../workshop11-dotnetapi/README.md) · [กลับหน้าหลัก](../README.md) · [กลับสารบัญ](#contents)
