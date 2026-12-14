using MatchArena.dao;
using Moq;

namespace MatchArena.Tests.TestHelpers;

internal static class MockDaoFactory
{
    public static Mock<IRatingUpdateDao> CreateRatingDao(
        RatingMatchData matchData)
    {
        Mock<IRatingUpdateDao> dao = new Mock<IRatingUpdateDao>();
        dao.Setup(repository => repository.ExecuteRatingUpdate(
                It.IsAny<int>(), 
 
Table of Contents
1	Case Study Overview	3
1.1	Key Functionalities	3
1.2	One Case Study for All Three Tracks	3
1.3	Learning Outcomes	3
1.4	Instructions and Submission	4
2	Technology Mapping by Track	5
2.1	Technology Stack	5
2.2	Project Structure	5
3	Database Design	6
3.1	Entities and Attributes	6
3.2	Relationships	6
3.3	Column Definitions	7
4	Application Design	9
4.1	Entity Classes	9
4.2	Service Interface — IMatchArenaService	9
4.3	In-Memory Analytics Methods	10
4.4	Database Connectivity	10
4.5	Service Implementation	11
4.6	Real-Time Processing (Console Simulation)	11
4.7	Exception Handling	12
4.8	Main Module	13
5	Unit Testing	14
6	Sprint Plan	15
6.1	Sprint Overview	15
6.2	Sprint 1 — Database (Days 1–2)	15
6.3	Sprint 2 — Object-Oriented Programming (Days 3–5)	16
6.4	Sprint 3 — Advanced Programming (Days 6–8)	16
6.5	Sprint 4 — Database Connectivity, Unit Testing and Integration (Days 9–12)	17
6.6	Sprint Ceremonies	17
7	Deliverables and Evaluation Checklist	18


1	Case Study Overview
This case study builds MatchArena, a Real-Time Multiplayer Matchmaking & Leaderboard, as a console-based application.
You're building MatchArena, a real-time backend for Nexus Games Studio. Nexus Games Studio operates a competitive online multiplayer game. Matchmaking currently runs as a batch job every 2 minutes, grouping whoever happens to be in the queue at that instant, regardless of how long they've actually been waiting or how well their skill ratings align.
1.1	Key Functionalities
Functionality	What the system must support
Continuous matchmaking	Continuous matchmaking that forms a match within seconds of enough compatible players being available, rather than waiting for a fixed batch tick.
Widening skill band	Skill-band matching that tightens over time the longer a player waits, rather than being fixed.
Live queue view	A live per-region, per-skill-tier queue depth and wait-time view.
Leaderboard updates	Near-real-time leaderboard rating updates immediately after each match result.

1.2	One Case Study for All Three Tracks
This case study is common to the Java, C# (.NET) and Python tracks. The problem statement, database schema, application layers, method contracts, exceptions, test scenarios and sprint plan are identical for every track. Only the language syntax, libraries and naming conventions differ — Section 2 maps every requirement to the technology of your track.
•	Every track builds the same SQL database (Section 3) and the same layered structure (Section 2.2).
•	Method names in this document are written in PascalCase, e.g. EnqueuePlayer(). Use your language's convention: enqueuePlayer() in Java, EnqueuePlayer() in C#, enqueue_player() in Python.
•	Trainers evaluate all tracks against the same deliverables checklist (Section 7).
1.3	Learning Outcomes
•	Design a normalised SQL schema with primary keys, foreign keys and constraints.
•	Apply control flow statements, loops, arrays and collections in a real application.
•	Use object-oriented principles: model real-world entities as classes and objects, encapsulate data and behaviour, and ensure code reusability.
•	Connect an application to a database and perform CRUD operations using your track's database driver.
•	Create and handle user-defined exceptions, and verify behaviour with unit tests.
•	Build a real-time pipeline in the console using lightweight concurrency, scheduled jobs and a live dashboard, and measure its end-to-end latency.
•	Plan and deliver work in four sprints — database, object-oriented programming, advanced programming, and database connectivity with unit testing and integration.
1.4	Instructions and Submission
•	Submit the assignment as a single file (zip) or through a GitHub link shared with the trainer and Hexavarsity.
•	Each sprint builds upon the previous one. By the end you will have a comprehensive console-based application implemented in Java, C# or Python with a strong focus on SQL schema design, control flow statements, loops, arrays, collections and database interaction.
•	This is a console-based application. All input and output happens in a menu-driven console. No web page, REST API or GUI is required.
•	Follow object-oriented principles throughout the assignment.
•	Use the latest version features of your track's technology (Section 2.1).
•	Throw user-defined exceptions from the corresponding methods and handle them in the main module.
•	Follow the directory structure given in Section 2.2.
2	Technology Mapping by Track
Use this section to translate each requirement into your track. Where a cell offers a choice, use the option configured for your batch.
2.1	Technology Stack
Requirement	Java	C# (.NET)	Python
Language version	JDK 21 or later (LTS)	.NET 8 or later (LTS), C# 12+	Python 3.13
Suggested IDE	IntelliJ IDEA / Eclipse	Visual Studio / VS Code	VS Code / PyCharm
Database	MySQL or SQL Server	MySQL or SQL Server	MySQL or SQL Server
Database connectivity	JDBC (java.sql.Connection)	ADO.NET (SqlConnection / MySqlConnection)	mysql-connector-python or pyodbc
Connection settings file	db.properties	appsettings.json	db.properties / config.ini (configparser)
Service contract	interface	interface	Abstract base class (abc.ABC)
Collections for results	List<Player>	List<Player>	list[Player]
User-defined exceptions	extends Exception (suffix Exception)	: Exception (suffix Exception)	class …(Exception) (suffix Error)
Unit testing	JUnit 5	NUnit or xUnit	unittest or pytest
Mocking library	Mockito	Moq	unittest.mock
Method naming	camelCase — enqueuePlayer()	PascalCase — EnqueuePlayer()	snake_case — enqueue_player()

2.2	Project Structure
All tracks follow the same layered structure. In Python, add an __init__.py file to every package folder so the modules can be imported.
Layer	Purpose	Java package	C# namespace	Python package
entity	Entity classes — one per table, no database access code	entity	Entity	entity/
dao	Service interface(s) + implementation (DB access)	dao	Dao	dao/
exception	User-defined exceptions	exception	Exceptions	exception/
util	Property reader (PropertyUtil) and DB connection (DBConnection)	util	Util	util/
main	MainModule — menu-driven console application	main	Main	main/
tests	Unit tests	src/test/java	test project	tests/

3	Database Design
Sprint 1 — Database
Designing the schema for MatchArena involves creating a structured representation of the database that stores information about Player, MatchmakingQueue, Matche, MatchParticipant, MatchResult, LeaderboardEntry and the relationships between them.
Name the database  MatchArenaDB. Add primary keys, foreign keys and the constraints shown, and insert at least 10 sample rows into each table (at least 200 rows into the highest-volume table), respecting all foreign key relationships.
3.1	Entities and Attributes
Entity	Attributes	Primary key	Foreign key(s)
Player	PlayerID, Username, Region, SkillRating, Status	PlayerID	—
MatchmakingQueue	QueueEntryID, PlayerID, Region, SkillRating, JoinedAt, Status	QueueEntryID	PlayerID → Player
Matche	MatchID, Region, FormedAt, Status	MatchID	—
MatchParticipant	ParticipantID, MatchID, PlayerID, Team	ParticipantID	MatchID → Matche
PlayerID → Player
MatchResult	ResultID, MatchID, WinningTeam, RecordedAt	ResultID	MatchID → Matche
LeaderboardEntry	EntryID, PlayerID, SkillRating, UpdatedAt	EntryID	PlayerID → Player

3.2	Relationships
Relationship	Type	How it is implemented
MatchmakingQueue – Player	Many-to-One	A MatchmakingQueue belongs to one Player, and a Player can have many MatchmakingQueues. MatchmakingQueue.PlayerID (FK) references Player.PlayerID.
MatchParticipant – Matche	Many-to-One	A MatchParticipant belongs to one Matche, and a Matche can have many MatchParticipants. MatchParticipant.MatchID (FK) references Matche.MatchID.
MatchParticipant – Player	Many-to-One	A MatchParticipant belongs to one Player, and a Player can have many MatchParticipants. MatchParticipant.PlayerID (FK) references Player.PlayerID.
MatchResult – Matche	Many-to-One	A MatchResult belongs to one Matche, and a Matche can have many MatchResults. MatchResult.MatchID (FK) references Matche.MatchID.
LeaderboardEntry – Player	Many-to-One	A LeaderboardEntry belongs to one Player, and a Player can have many LeaderboardEntries. LeaderboardEntry.PlayerID (FK) references Player.PlayerID.

3.3	Column Definitions
Create every table with the columns, types and constraints below. Logical types are mapped to your database in the table at the end of this section.
1. Player table
Column	Type and constraint	Description
PlayerID (Primary Key)	integer, primary key, auto-generated	Unique identifier for each player.
Username	text(50), unique	Username of the player.
Region	text(20)	Region of the player.
SkillRating	integer, default 1000	Skill rating of the player.
Status	text(20), default Offline	Current status of the player.

2. MatchmakingQueue table
Column	Type and constraint	Description
QueueEntryID (Primary Key)	big integer, primary key, auto-generated	Unique identifier for each matchmaking queue.
PlayerID (Foreign Key)	integer	Foreign key referencing the Player table.
Region	text(20)	Region of the matchmaking queue.
SkillRating	integer	Skill rating of the matchmaking queue.
JoinedAt	timestamp (microseconds)	Date and time when the matchmaking queue was joined.
Status	text(20), default Waiting	Current status of the matchmaking queue.
Index	index on (Region, Status)	Speeds up the most frequent lookups on this table.

3. Matche table
Column	Type and constraint	Description
MatchID (Primary Key)	integer, primary key, auto-generated	Unique identifier for each matche.
Region	text(20)	Region of the matche.
FormedAt	timestamp (microseconds)	Date and time when the matche was formed.
Status	text(20), default InProgress	Current status of the matche.

4. MatchParticipant table
Column	Type and constraint	Description
ParticipantID (Primary Key)	integer, primary key, auto-generated	Unique identifier for each match participant.
MatchID (Foreign Key)	integer	Foreign key referencing the Matche table.
PlayerID (Foreign Key)	integer	Foreign key referencing the Player table.
Team	integer	Team of the match participant.

5. MatchResult table
Column	Type and constraint	Description
ResultID (Primary Key)	integer, primary key, auto-generated	Unique identifier for each match result.
MatchID (Foreign Key)	integer	Foreign key referencing the Matche table.
WinningTeam	integer	Winning team of the match result.
RecordedAt	timestamp (microseconds)	Date and time when the match result was recorded.

6. LeaderboardEntry table
Column	Type and constraint	Description
EntryID (Primary Key)	integer, primary key, auto-generated	Unique identifier for each leaderboard entry.
PlayerID (Foreign Key)	integer	Foreign key referencing the Player table.
SkillRating	integer	Skill rating of the leaderboard entry.
UpdatedAt	timestamp (microseconds)	Date and time when the leaderboard entry was updated.

Logical data types
Logical type	MySQL 8	SQL Server
Auto-generated integer key	INT AUTO_INCREMENT	INT IDENTITY(1,1)
Text	VARCHAR(n)	NVARCHAR(n)
Money	DECIMAL(p,s)	DECIMAL(p,s)
Date and time	DATETIME / DATETIME(6)	DATETIME2 / DATETIME2(6)
True / false	BOOLEAN	BIT
JSON	JSON	NVARCHAR(MAX) with an ISJSON check

4	Application Design
4.1	Entity Classes
Sprint 2 — Object-Oriented Programming
Create a model/entity class for each table in the entity layer, with private variables, a default and a parameterised constructor, and getters and setters. Entity classes must not contain database access code. Simple domain behaviour and validation rules listed in the class table below belong in the classes themselves; workflows that span several entities belong in the service layer.
Track	How to implement the entity rules
Java	private fields, default and parameterised constructors, public getters and setters.
C# (.NET)	private backing fields exposed through public properties (get; set;), default and parameterised constructors.
Python	Attributes prefixed with _, __init__ with default parameter values, and @property getters and setters.

Class	Properties
Player	PlayerID, Username, Region, SkillRating, Status
MatchmakingQueue	QueueEntryID, PlayerID, Region, SkillRating, JoinedAt, Status
Matche	MatchID, Region, FormedAt, Status
MatchParticipant	ParticipantID, MatchID, PlayerID, Team
MatchResult	ResultID, MatchID, WinningTeam, RecordedAt
LeaderboardEntry	EntryID, PlayerID, SkillRating, UpdatedAt

Domain modelling requirements:
•	Model MatchmakingStrategy as an abstract class with RankedStrategy (strict skill band) and CasualStrategy (loose skill band, faster matching) subtypes — demonstrate polymorphism forming matches from the same queue under different strategies.
4.2	Service Interface — IMatchArenaService
Sprint 3 — Advanced Programming
Keep the interface and its implementation in the dao layer. Java and C# use an interface; Python uses an abstract base class with @abstractmethod. Create IMatchArenaService with the following methods and implement it in MatchArenaServiceImpl.
Method	Description
EnqueuePlayer(playerId, region)	Adds a player to the matchmaking queue.
DequeuePlayer(queueEntryId)	Removes a player from the queue (they canceled).
FormMatch(region)	Scans the region's queue for a compatible group of players and forms a match, atomically claiming them.
SubmitMatchResult(matchId, winningTeam)	Records the outcome of a completed match.
UpdateRating(playerId, matchId)	Recalculates a player's skill rating from a match result (e.g. an Elo-style update).
GetLeaderboardSnapshot(region, topN)	Returns the current top-N leaderboard for a region.
BanPlayer(playerId, duration, reason)	Temporarily bans a player from queueing.
UnbanPlayer(playerId)	Lifts an active ban.

4.3	In-Memory Analytics Methods
Sprint 3 — Advanced Programming
Implement these methods on in-memory collections (no database access). Each must handle its edge cases, such as an empty list.
Method	Requirement
GetPlayersByStatus(players, status)	Filter the collection by the given status and return the matching items.
GetQueueDepthByRegion(entries)	Group the items by region and count how many fall into each group.
GetLongWaitingPlayers(entries, now, threshold)	Return the items that match the long-wait condition, evaluated in memory on the supplied collection.
GetTopPlayers(players, topN)	Sort by skillRating descending and return the topN.

4.4	Database Connectivity
Sprint 4 — Database Connectivity, Unit Testing and Integration
Write code to establish a connection to your SQL database. Create these utility classes in the util layer:
•	PropertyUtil with a static method getPropertyString() that reads a property file containing the connection details — hostname, database name, username, password and port number — and returns a connection string.
•	DBConnection with a static variable connection and a static method getConnection() that returns the connection, creating it with the string from PropertyUtil.getPropertyString().
•	Good practice: never hard-code credentials in the source code — keep them only in the settings file. Use parameterised statements only, and close the connection when the operation is finished.
Track	Library	Open a connection	Run SQL statements
Java	JDBC + MySQL Connector/J or Microsoft JDBC Driver	Connection (DriverManager)	PreparedStatement
C#	ADO.NET	SqlConnection / MySqlConnection	SqlCommand / MySqlCommand with parameters
Python	mysql-connector-python or pyodbc	connect()	cursor.execute() with parameters

•	The event-recording method should use a parameterised batch (batch execution) when the pipeline flushes a buffer of events, rather than one round-trip per event.
•	The alert/decision-raising method should be wrapped in a transaction where it needs to update more than one row atomically (e.g. inserting the record AND updating a status column).
4.5	Service Implementation
Sprint 4 — Database Connectivity, Unit Testing and Integration
Create the service class MatchArenaServiceImpl in the dao layer, implementing IMatchArenaService.
Give it a static (class-level) variable connection, assigned in the constructor by calling DBConnection.getConnection().
Provide implementations for all methods in the interface, using parameterised SQL queries to prevent SQL injection.
4.6	Real-Time Processing (Console Simulation)
Sprint 3 — Advanced Programming
Unlike a typical CRUD application, this case study processes a continuous stream of events. Simulate the stream inside the console application and build the pipeline below.
Part	What to build
Simulated Player Queue Stream	Write a QueueJoinProducer per simulated player, joining the queue at randomized intervals across regions and skill ratings, one virtual thread per simulated player session.
Scheduled Skill-Band Widening Sweep	Run a scheduled job (ScheduledExecutorService / PeriodicTimer / timer thread) every 10 seconds that widens the acceptable skill-rating band for players who have waited beyond a threshold, so a long wait trades a little match quality for a faster match rather than waiting indefinitely.
Concurrent Regional Queue Aggregation	Compute every region's live queue depth and average wait concurrently with concurrent futures (concurrent futures.allOf / Task.WhenAll / asyncio.gather) for the live-ops dashboard.
Match-Found Fan-Out	When a match forms, notify every matched player's client concurrently via concurrent futures.
Measuring What Matters	Instrument the pipeline to record the elapsed time between a player joining the queue and being placed into a formed match. Your unit tests must assert this end-to-end latency stays under 15 seconds under a simulated load of 2,000 simulated concurrent players queueing across 5 regions — this number, not just "the code compiles," is the real acceptance criterion for this case study.

Concurrency building blocks by track
Need	Java	C#	Python
Many lightweight producers	Virtual threads	Tasks (async / await)	asyncio tasks or a few threads
Bounded queue	ArrayBlockingQueue	Channel<T> (bounded)	queue.Queue(maxsize=n)
Worker pool	ExecutorService	Consumer tasks	ThreadPoolExecutor
Scheduled job	ScheduledExecutorService	PeriodicTimer	threading.Timer
Wait for many results	CompletableFuture.allOf	Task.WhenAll	asyncio.gather
Mutual exclusion	synchronized / ReentrantLock	lock / SemaphoreSlim	threading.Lock

4.7	Exception Handling
Sprint 3 — Advanced Programming
Create the exceptions in the exception layer. Throw them from the service methods whenever needed, and handle all exceptions in the main module. Use the suffix Exception in Java and C#, and the suffix Error in Python (for example InsufficientBalanceError).
Exception	Thrown when
PlayerNotFoundException	An action references a playerId that does not exist.
PlayerBannedException	A currently-banned player attempts to join the matchmaking queue.

•	Raise exceptions from the service layer or the type that detects the problem, never from the console menu itself, and handle them in the main method.
•	When you wrap a lower-level error such as a database error, keep the original cause (Java super(message, cause); C# innerException; Python raise ... from e).
•	For every exception write a unit test that proves it is raised under the described condition and that valid input does not raise it.
4.8	Main Module
Sprint 4 — Database Connectivity, Unit Testing and Integration
Create the MainModule class in the main layer as the MatchArenaApp console application. It, on startup, spins up the pipeline from simulated producers and then refreshes a simple live-updating text dashboard every few seconds, showing:
#	The console must show or allow
1	Live per-region queue depth and average wait time.
2	A running matches-formed-per-minute throughput counter.
3	The current top-10 regional leaderboard, refreshed continuously.
4	A menu option to manually ban or unban a player.

5	Unit Testing
Sprint 4 — Database Connectivity, Unit Testing and Integration
Creating unit test cases is essential to ensure the MatchArena system functions correctly and reliably. Use your track's framework — JUnit 5 (Java), NUnit or xUnit (C#), unittest or pytest (Python). The scenarios below are the starting point for your test suite; write at least 25 test cases in total. Service-layer tests must not need a real database — mock the dao interface.
ID	Area	Test scenario	Expected result
TC01	Matchmaking	Enough compatible players are in the queue.	A match forms with correctly balanced teams.
TC02	Matchmaking	Too few compatible players are in the queue.	The queue is unchanged; no match is forced.
TC03	Skill band	A player waits beyond the widening threshold.	The player is matched against a wider skill band than a freshly queued player.
TC04	Exceptions	A banned player attempts to queue.	PlayerBannedException is raised.
TC05	Exceptions	Enqueue a player ID that does not exist.	PlayerNotFoundException is raised with the correct message.
TC06	Polymorphism	Form matches from the same queue using RankedStrategy and CasualStrategy.	Ranked uses a strict skill band and Casual a looser one, with no type-checking in the caller.
TC07	Concurrency	Run two simultaneous FormMatch attempts in the same region.	No player is ever claimed into two matches.
TC08	Analytics	Call GetQueueDepthByRegion, GetLongWaitingPlayers and GetTopPlayers with normal data, an empty list and ties.	Correct counts and ranking; empty input returns an empty result.
TC09	Service	Update a rating after a match result with the dao interface mocked.	The rating is recalculated and saved once; no real database is needed.
TC10	Latency	Queue 2,000 simulated concurrent players across 5 regions.	Each player is placed in a match within 15 seconds.

•	For every custom exception write a test that proves it is raised under the described condition and that valid input does not raise it.
•	Include at least one data-driven (parameterised) test that exercises one boundary rule with several input values, and at least one test that asserts the exception type and message together.
•	Tip: run the tests against a separate test database, or clean up the rows each test creates, so tests can run in any order.
6	Sprint Plan
The case study is delivered in four sprints over 12 working days. Each sprint builds on the previous one and ends with a short demo to the trainer; feedback is applied in the next sprint. Adjust the day ranges to your batch calendar if needed; the order of tasks stays the same for every track.
6.1	Sprint Overview
Sprint	Days	Sprint goal	Key deliverables
Sprint 1	Days 1–2	Database	ER diagram, SQL scripts (tables, constraints and sample data), verified schema
Sprint 2	Days 3–5	Object-oriented programming	Entity classes, class hierarchy, interfaces and abstract classes, encapsulation, business rules, console demo of the domain model
Sprint 3	Days 6–8	Advanced programming	Service interfaces, custom exceptions, collection-based analytics, simulated stream with bounded queue and worker pool, scheduled sweep, concurrent aggregation and fan-out
Sprint 4	Days 9–12	Database connectivity, unit testing and integration	Utility classes, JDBC / database implementation of every service method, console dashboard (MainModule), latency measurement, unit tests, integration, README and demo

6.2	Sprint 1 — Database (Days 1–2)
Task ID	Task	Details	Est. (hrs)
S1-T1	Set up repository and project	Create the Git repository and a project for your track with the entity, dao, exception, util, main and tests layers	2
S1-T2	Design the ER diagram	6 entities (Player, MatchmakingQueue, Matche, MatchParticipant, MatchResult, LeaderboardEntry) and all 5 relationships	3
S1-T3	Write the DDL scripts	CREATE TABLE statements for all 6 tables in MatchArenaDB with primary keys, foreign keys and the constraints in Section 3.3	4
S1-T4	Insert sample data	At least 10 sample rows in every table (at least 200 in the highest-volume table), respecting every foreign key	2
S1-T5	Verify the schema	Insert one valid and one invalid row for each unique, check, default and foreign key constraint and confirm the database accepts or rejects it correctly	3
S1-T6	Sprint 1 review	Demo the schema and sample data; commit and tag sprint-1	1

6.3	Sprint 2 — Object-Oriented Programming (Days 3–5)
Task ID	Task	Details	Est. (hrs)
S2-T1	Create the entity classes	Player, MatchmakingQueue, Matche, MatchParticipant, MatchResult, LeaderboardEntry with private variables, default and parameterised constructors, getters and setters	4
S2-T2	Build the domain model	The abstract type, its subtypes and the polymorphic behaviour from Section 4.1	5
S2-T3	Apply encapsulation and validation	Validate values in setters and constructors; keep database access out of the entity classes	3
S2-T4	Write a console demo of the domain model	Create objects, call their methods and show polymorphism and rule violations without a database	3
S2-T5	Sprint 2 review	Demo the domain model; commit and tag sprint-2	1

6.4	Sprint 3 — Advanced Programming (Days 6–8)
Use the advanced features of your track: collections and generics, exception handling, lambdas and functional-style processing, and concurrency (Java: collections, streams, executors; C#: collections, LINQ, async / await; Python: collections, comprehensions, asyncio).
Task ID	Task	Details	Est. (hrs)
S3-T1	Define the service interface	IMatchArenaService with all 8 method signatures from Section 4.2	3
S3-T2	Create custom exceptions	2 exceptions: PlayerNotFoundException, PlayerBannedException	2
S3-T3	Implement the in-memory analytics	GetPlayersByStatus(), GetQueueDepthByRegion(), GetLongWaitingPlayers(), GetTopPlayers() on collections, with their edge cases	4
S3-T4	Build the simulated stream and queue	Simulated Player Queue Stream: one producer per simulated source publishing to a bounded queue, consumed by a worker pool	5
S3-T5	Build the sweep, aggregation and fan-out	Scheduled Skill-Band Widening Sweep, Concurrent Regional Queue Aggregation, Match-Found Fan-Out using scheduled jobs and concurrent futures	5
S3-T6	Implement the processing rules in memory	Run the service rules against in-memory collections so the pipeline works before the database is connected	5
S3-T7	Code review and refactor	Naming conventions, collection and exception usage, removing duplicated code	2
S3-T8	Sprint 3 review	Demo services, exceptions and the simulated pipeline; tag sprint-3	1

6.5	Sprint 4 — Database Connectivity, Unit Testing and Integration (Days 9–12)
Task ID	Task	Details	Est. (hrs)
S4-T1	Create the settings file and PropertyUtil	Store hostname, database name, username, password and port; getPropertyString() returns the connection string	2
S4-T2	Create DBConnection	Static connection and getConnection(); verify a successful connection	2
S4-T3	Implement MatchArenaServiceImpl (first group)	EnqueuePlayer(), DequeuePlayer(), FormMatch(), SubmitMatchResult() with parameterised queries	6
S4-T4	Implement MatchArenaServiceImpl (second group)	UpdateRating(), GetLeaderboardSnapshot(), BanPlayer(), UnbanPlayer(); use a transaction where more than one row must change atomically	6
S4-T5	Build the MainModule	Live console dashboard and menu (Section 4.8)	4
S4-T6	Add input validation and exception handling	Handle the custom exceptions and invalid input with clear messages; the console must never crash	2
S4-T7	Write the domain unit tests	Test cases TC01–TC09	4
S4-T8	Measure end-to-end latency	Measuring What Matters: assert the latency target in test case TC10	3
S4-T9	Integration testing and bug fixing	Run every menu option or pipeline stage end to end against the database with valid and invalid data; fix defects	4
S4-T10	Write the README	Setup steps, database scripts, how to run the app and tests, sample screenshots	2
S4-T11	Final submission and demo	Push to GitHub (or zip), share with the trainer and Hexavarsity; 10-minute demo	2

6.6	Sprint Ceremonies
Daily stand-up (15 minutes): what I finished, what I will do next, and anything blocking me.
Task board: track every task ID in To Do, In Progress and Done columns.
Sprint review: demo the sprint's deliverables to the trainer at the end of each sprint.
Retrospective (10 minutes): note one thing to keep and one thing to improve in the next sprint.
7	Deliverables and Evaluation Checklist
Use this checklist before each sprint review and before the final submission. Trainers use the same list for all three tracks.
#	Deliverable	Sprint	Done
1	ER diagram and SQL scripts (tables, constraints and sample data) for MatchArenaDB	1	☐
2	Entity classes for Player, MatchmakingQueue, Matche, MatchParticipant, MatchResult and the remaining classes	2	☐
3	Class hierarchy, interfaces, business rules and a console demo of the domain model	2	☐
4	IMatchArenaService with all 8 method signatures	3	☐
5	2 custom exceptions, thrown and handled	3	☐
6	Simulated stream, scheduled sweep, concurrent aggregation and fan-out	3	☐
7	Settings file, PropertyUtil and DBConnection	4	☐
8	MatchArenaServiceImpl with all 8 methods using parameterised queries	4	☐
9	Console dashboard and menu-driven MainModule	4	☐
10	Unit tests TC01–TC10 passing (including the latency assertion)	4	☐
11	README with setup and run instructions	4	☐
12	Code follows the layered structure and the track's naming conventions	All	☐
13	Single-file submission or GitHub link shared with the trainer and Hexavarsity	4	☐

 
¬¬ 

¬¬


About Hexaware

Hexaware is a global technology and business process services company. Our 28,400 Hexawarians wake up every day with a singular purpose; to create smiles through great people and technology. With this purpose gaining momentum, we are well on our way to realizing our vision of being the most loved digital transformation partner in the world. We also seek to protect the planet and build a better tomorrow for our customers, employees, partners, investors, and the communities in which we operate.

With 45+ offices in 19 countries, we empower enterprises worldwide to realize digital transformation at scale and speed by partnering with them to build, transform, run, and optimize their technology and business processes.


Learn more about Hexaware at www.hexaware.com

                It.IsAny<int>(),
                It.IsAny<Func<RatingMatchData, int>>()))
            .Returns((
                int playerId,
                int matchId,
                Func<RatingMatchData, int> calculateRating) =>
                calculateRating(matchData));
        return dao;
    }
}
