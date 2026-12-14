# MatchArena

**A C#-Based Multiplayer Matchmaking System with SQL Server Integration**

MatchArena is a C# console application designed to manage multiplayer matchmaking operations. It combines SQL Server-backed player and match management with real-time in-memory simulation, dynamic matchmaking strategies, queue analytics, and automated testing.

The application supports player management, matchmaking, rating updates, regional leaderboards, player moderation, and match notifications through a structured service-oriented architecture.

---

## Key Features

- **Player Management:** Add and manage players with unique usernames and regional information.
- **Queue Management:** Enqueue and dequeue players with database-generated queue IDs.
- **Match Formation:** Create matches based on player ratings, availability, and regional compatibility.
- **Dynamic Matchmaking:** Support Ranked and Casual matchmaking strategies.
- **Skill-Based Matching:** Gradually widen Ranked matchmaking compatibility based on waiting time.
- **Rating Management:** Recalculate player ratings after match results.
- **Regional Leaderboards:** Display player rankings based on updated ratings.
- **Player Moderation:** Ban and unban players.
- **Match Notifications:** Generate match-found alerts.
- **Real-Time Simulation:** Display a live dashboard with queue activity, throughput, and leaderboard information.
- **Database Integration:** Persist application operations using Microsoft SQL Server.
- **Automated Testing:** Include xUnit-based unit and acceptance tests.

---

## Technology Stack

| Technology | Purpose |
|---|---|
| C# | Application development |
| .NET 10 | Application framework |
| Microsoft SQL Server | Relational database |
| Microsoft.Data.SqlClient | Database connectivity |
| ADO.NET | Database operations |
| xUnit | Unit and acceptance testing |
| Moq | Dependency mocking |
| Visual Studio | Development environment |
| Git & GitHub | Version control |

---

## Prerequisites

Ensure the following are installed:

- .NET 10 SDK
- Microsoft SQL Server (local or remote instance)
- SQL Server Management Studio (SSMS) or an equivalent database management tool
- Visual Studio or Visual Studio Code

---

## Database Configuration

### 1. Create the Database

Create a database named `MatchArenaDB` in SQL Server.

### 2. Execute the Database Schema

Run the following SQL script against the database:

`Database/MatchArenaSchema.sql`

### 3. Configure the Database Connection

The application supports two configuration files:

- `config/db.properties`
- `Configuration/dbsettings.json`

When both files are available, `config/db.properties` takes priority.

**Option A: Properties Configuration**

Create or update `config/db.properties`:

```properties
hostname=localhost
database=MatchArenaDB
username=
password=
port=
authentication=Windows
trustServerCertificate=true
```

**Option B: JSON Configuration**

Alternatively, configure `Configuration/dbsettings.json`:

```json
{
  "hostname": "localhost",
  "database": "MatchArenaDB",
  "username": "",
  "password": "",
  "port": "",
  "authentication": "Windows",
  "trustServerCertificate": true
}
```

**Authentication Options**

- Windows Authentication: Set `authentication=Windows`.
- SQL Server Authentication: Set `authentication=Sql` and provide the SQL Server username and password.

For Windows Authentication, the username and password fields must be present but can remain empty.

Leave the port empty to use the default SQL Server port.

> **Security Note:** Never commit real database passwords, credentials, or sensitive connection strings to GitHub. Use local configuration files or environment-specific secrets.

---

## Build and Run

Execute the following commands from the directory containing `MatchArena.csproj`.

**Restore Dependencies**

```powershell
dotnet restore .\MatchArena.csproj
```

**Build the Application**

```powershell
dotnet build .\MatchArena.csproj
```

**Run the Application**

```powershell
dotnet run --project .\MatchArena.csproj
```

### Application Startup

At startup, MatchArena launches a live matchmaking simulation across five regions.

- The simulation runs entirely in memory.
- It does not create SQL Server player records.
- Press **Enter** to stop the simulation and access the main menu.
- Main menu operations use SQL Server for persistent player, queue, match, rating, and leaderboard operations.

---

## Application Menu

| Option | Functionality |
|:---:|---|
| 1 | Add a new player |
| 2 | Enqueue a player |
| 3 | Dequeue a player using Queue Entry ID |
| 4 | Form a match for a selected region |
| 5 | Submit a match result |
| 6 | Update a participant's rating |
| 7 | Display the regional leaderboard |
| 8 | Ban or unban a player |
| 9 | Raise a match alert |
| 0 | Exit the application |

### Important Workflow Details

1. Adding a player does not automatically enqueue them.
2. Enqueue at least two online players in the same region to form a match.
3. Use the generated **Player ID** when adding a player to the queue.
4. Use the generated **Queue Entry ID** when dequeuing a player.
5. The application displays generated IDs during the respective operations.

---

## Matchmaking Algorithm

MatchArena implements skill-based matchmaking with dynamic compatibility adjustments.

### Ranked Matchmaking

| Parameter | Configuration |
|---|---|
| Initial rating difference | 50 points |
| Waiting-time interval | 10 seconds |
| Compatibility increase | 50 points |
| Maximum rating difference | 500 points |

The allowed skill-rating difference increases by 50 points for every 10 seconds a player waits, up to a maximum of 500 points.

### Match Formation Logic

- Players are matched within the selected region.
- Player ratings determine matchmaking compatibility.
- The system searches for compatible players rather than allowing an unmatched older queue entry to block other eligible players.
- Selected players are assigned alternately to Team A and Team B.
- Each match supports up to 10 players.

### Matchmaking Strategies

- **Ranked:** Prioritizes players with compatible skill ratings.
- **Casual:** Supports a more flexible matchmaking experience.

---

## Testing

MatchArena includes automated unit and acceptance tests using xUnit and Moq.

### Run Automated Tests

Execute the following command from the project directory:

```powershell
dotnet test .\MatchArena.Tests\MatchArena.Tests.csproj
```

### Test Components

| Component | Description |
|---|---|
| xUnit | Automated test execution |
| Moq | Mocking dependencies |
| MatchArena.Tests | Unit and acceptance tests |
| Tests | Sprint demonstrations and database-oriented checks |

**Current Workspace Note:** The automated test project currently has a compilation issue in `MatchArena.Tests/TestHelpers/MockDaoFactory.cs` because the file contains invalid pasted text. Restore the helper to valid C# before running the test suite.

---

## Project Structure

```text
MatchArena/
│
├── Program.cs
│
├── main/
│   └── Application startup, simulation and console menu
│
├── dao/
│   └── Service interfaces, data access and service implementations
│
├── Entities/
│   └── Player, Match, Queue, Result and Leaderboard models
│
├── Matchmaking/
│   └── Skill-band management and player selection
│
├── Strategies/
│   └── Ranked and Casual matchmaking strategies
│
├── Services/
│   └── Matchmaking engine and queue producers
│
├── Pipeline/
│   └── Queue workers, scheduled updates and pipeline metrics
│
├── Analytics/
│   └── Regional analytics and dashboard models
│
├── Notifications/
│   └── Match-found notification implementation
│
├── Exceptions/
│   └── Custom application exceptions
│
├── Util/
│   └── Database connection, configuration and event batching
│
├── Database/
│   └── MatchArenaSchema.sql
│
├── Configuration/
│   └── Database settings
│
├── config/
│   └── db.properties
│
├── MatchArena.Tests/
│   └── xUnit tests and test helpers
│
└── Tests/
    └── Sprint demonstrations and database checks
```

---

## Documentation

Additional project documentation:

- [Sprint 4 Unit Test Report](../Docs/Sprint4_Unit_Test_Report.md)
- [Project File Guide](../Docs/Project_File_Guide.md)

---

## Future Enhancements

Potential areas for future development include:

- Web-based matchmaking dashboard.
- Real-time multiplayer communication.
- Advanced matchmaking algorithms.
- Enhanced performance monitoring.
- Expanded automated integration testing.

---

## Author

**Dharshini Senthil**

**Project:** MatchArena  
**Domain:** Multiplayer Matchmaking System  
**Platform:** C# | .NET 10 | SQL Server

---

*MatchArena — Building a scalable, skill-based matchmaking experience through C#, database integration, and structured software architecture.*
