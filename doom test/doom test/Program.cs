using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.IO;

namespace Doom_ver2
{
    // tile types can be added more for variety
    public enum TileType
    {
        outside,
        innerwall,
        outerWall,
        Floor,
        PlayerSpawn,
        EnemySpawn,
        next_level,
        Exit,
        EnemyBullet,
        PlayerBullet
    }

    public enum Direction { Up, Down, Left, Right, None }

    // Simple bullet class
    public class Bullet
    {
        public int X;
        public int Y;
        public Direction Dir;
        public bool FromPlayer; // true if fired by player
        public DateTime LastMoveTime; // to implement 1 second per tile
        public bool IsDead = false;

        public Bullet(int x, int y, Direction dir, bool fromPlayer)
        {
            X = x; Y = y; Dir = dir; FromPlayer = fromPlayer; LastMoveTime = DateTime.UtcNow;
        }
    }

    // Enemy with customizable path
    public class Enemy
    {
        public int X;
        public int Y;
        public Direction Facing = Direction.Left;
        public bool IsDead = false;
        public List<(int x, int y)> Path = new List<(int x, int y)>();
        private int pathIndex = 0;
        public TimeSpan MoveInterval = TimeSpan.FromMilliseconds(500);
        private DateTime lastMove = DateTime.UtcNow;

        public Enemy(int x, int y)
        {
            X = x; Y = y;
        }

        // call this each game tick, enemy will move along its Path when its interval elapses
        public void UpdateMovement()
        {
            if (Path == null || Path.Count == 0) return;
            if ((DateTime.UtcNow - lastMove) < MoveInterval) return;
            pathIndex = (pathIndex + 1) % Path.Count;
            (int nx, int ny) = Path[pathIndex];
            // update facing based on movement direction
            if (nx > X) Facing = Direction.Right;
            else if (nx < X) Facing = Direction.Left;
            else if (ny > Y) Facing = Direction.Down;
            else if (ny < Y) Facing = Direction.Up;
            X = nx; Y = ny;
            lastMove = DateTime.UtcNow;
        }
    }

    public class Map
    {
        public TileType[,] Tiles { get; private set; }
        private int width;
        private int height;
        private int playerX;
        private int playerY;
        private Direction playerFacing = Direction.Up;
        private int playerHP = 3;

        private List<Enemy> enemies = new List<Enemy>();
        private List<Bullet> bullets = new List<Bullet>();

        private bool gameRunning = true;
        private DateTime lastDraw = DateTime.UtcNow;

        public Map(int height, int width)
        {
            this.height = height;
            this.width = width;
            Tiles = new TileType[height, width];
            GenerateMap();
            // manual enemy spawns - edit here to set spawns and paths
            SetupEnemiesTemplate();
            // start the game loop (real-time)
            GameLoop();
        }

        private void GenerateMap()
        {
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    if (y == 0 || y == height - 1 || x == 0 || x == width - 1)
                        Tiles[y, x] = TileType.outerWall;
                    else
                        Tiles[y, x] = TileType.Floor;
                }
            }

            // center spawn of player
            playerX = width / 2;
            playerY = height / 2;
            Tiles[playerY, playerX] = TileType.PlayerSpawn;

            // exit point example
            Tiles[1, width - 2] = TileType.Exit;

            // inner walls for level design example
            Tiles[5, 5] = TileType.innerwall;
            Tiles[6, 5] = TileType.innerwall;
            Tiles[7, 5] = TileType.innerwall;
        }

        // Edit this method to place enemies and define their Path lists.
        private void SetupEnemiesTemplate()
        {
            // Example: spawn 3 enemies with different movement templates
            Enemy e1 = new Enemy(3, 3);
            e1.Path = new List<(int x, int y)> { (3, 3), (6, 3), (6, 6), (3, 6) }; // square patrol
            enemies.Add(e1);

            Enemy e2 = new Enemy(width - 4, 3);
            e2.Path = new List<(int x, int y)> { (width - 4, 3), (width - 6, 3) }; // horizontal patrol
            enemies.Add(e2);

            Enemy e3 = new Enemy(3, height - 4);
            // static enemy: empty path
            enemies.Add(e3);

            // place enemies on Tiles array for initial draw
            foreach (var en in enemies)
            {
                if (IsInBounds(en.X, en.Y)) Tiles[en.Y, en.X] = TileType.EnemySpawn;
            }
        }

        private bool IsInBounds(int x, int y)
        {
            return x >= 0 && x < width && y >= 0 && y < height;
        }

        private void Draw()
        {
            // limit redraws to ~10 times per second to reduce flicker
            if ((DateTime.UtcNow - lastDraw).TotalMilliseconds < 80) return;
            lastDraw = DateTime.UtcNow;

            // build frame in an off-screen buffer
            Console.CursorVisible = false;
            var sb = new StringBuilder();
            int consoleWidth = Console.WindowWidth;
            int leftPadding = Math.Max(0, (consoleWidth - width) / 2);

            for (int y = 0; y < height; y++)
            {
                if (leftPadding > 0) sb.Append(' ', leftPadding);
                for (int x = 0; x < width; x++)
                {
                    // draw priority: bullets > player > enemies > tiles
                    // check bullets at this position
                    var b = bullets.FirstOrDefault(bb => bb.X == x && bb.Y == y && !bb.IsDead);
                    if (b != null) { sb.Append(b.FromPlayer ? '*' : 'o'); continue; }
                    // player
                    if (playerX == x && playerY == y) { sb.Append('P'); continue; }
                    // enemy
                    var en = enemies.FirstOrDefault(ee => ee.X == x && ee.Y == y && !ee.IsDead);
                    if (en != null) { sb.Append('E'); continue; }
                    // map tiles
                    switch (Tiles[y, x])
                    {
                        case TileType.outerWall: sb.Append('#'); break;
                        case TileType.innerwall: sb.Append('@'); break;
                        case TileType.Floor: sb.Append('.'); break;
                        case TileType.Exit: sb.Append('X'); break;
                        default: sb.Append('.'); break;
                    }
                }
                sb.AppendLine();
            }
            sb.AppendLine($"HP: {playerHP}   Enemies: {enemies.Count(e => !e.IsDead)}   Bullets: {bullets.Count(b => !b.IsDead)}");
            sb.AppendLine("Move with W A S D. Press SPACE to shoot in facing direction. Reach the 'X' to exit.");

            // draw buffer in one write to reduce flicker
            try
            {
                Console.SetCursorPosition(0, 0);
            }
            catch { /* ignore if console size changed */ }
            Console.Write(sb.ToString());
        }

        // Main game loop - runs in real-time
        private void GameLoop()
        {
            DateTime lastTick = DateTime.UtcNow;
            while (gameRunning)
            {
                // handle input without blocking
                HandleInput();

                // update bullets (they only move 1 tile per second)
                UpdateBullets();

                // enemies movement and AI
                UpdateEnemies();

                // draw
                Draw();

                // check end conditions
                if (playerHP <= 0) { Console.Clear(); Console.WriteLine("You died!"); Console.ReadKey(); return; }

                // win if all enemies are dead OR player reached the exit tile
                bool playerAtExit = IsInBounds(playerX, playerY) && Tiles[playerY, playerX] == TileType.Exit;
                if (enemies.All(e => e.IsDead) || playerAtExit)
                {
                    Console.Clear();
                    if (playerAtExit) Console.WriteLine("You reached the exit! You win!");
                    else Console.WriteLine("All enemies defeated! You win!");
                    Console.ReadKey();
                    return;
                }

                // small sleep to reduce CPU usage (tick every 50ms)
                Thread.Sleep(50);
            }
        }

        private void HandleInput()
        {
            while (Console.KeyAvailable)
            {
                var key = Console.ReadKey(true).Key;
                int nx = playerX, ny = playerY;
                switch (key)
                {
                    case ConsoleKey.W: ny--; playerFacing = Direction.Up; break;
                    case ConsoleKey.S: ny++; playerFacing = Direction.Down; break;
                    case ConsoleKey.A: nx--; playerFacing = Direction.Left; break;
                    case ConsoleKey.D: nx++; playerFacing = Direction.Right; break;
                    case ConsoleKey.Spacebar:
                        // spawn bullet at player's position moving in facing direction
                        bullets.Add(new Bullet(playerX, playerY, playerFacing, true));
                        break;
                }

                // move if destination is floor or exit
                if (IsInBounds(nx, ny) && Tiles[ny, nx] != TileType.outerWall && Tiles[ny, nx] != TileType.innerwall)
                {
                    // update tile map (optional -- we use separate player/enemy positions)
                    playerX = nx; playerY = ny;
                }
            }
        }

        private void UpdateBullets()
        {
            foreach (var b in bullets.Where(bb => !bb.IsDead).ToList())
            {
                if ((DateTime.UtcNow - b.LastMoveTime).TotalSeconds < 0.15) continue; // wait for 0.5 second per tile (2 tiles/sec)

                // compute next position
                int nx = b.X, ny = b.Y;
                switch (b.Dir)
                {
                    case Direction.Up: ny--; break;
                    case Direction.Down: ny++; break;
                    case Direction.Left: nx--; break;
                    case Direction.Right: nx++; break;
                    default: b.IsDead = true; break;
                }

                // check bounds
                if (!IsInBounds(nx, ny)) { b.IsDead = true; continue; }

                // check collision with walls
                if (Tiles[ny, nx] == TileType.outerWall || Tiles[ny, nx] == TileType.innerwall)
                {
                    b.IsDead = true; continue;
                }

                // check collision with enemies / player
                if (b.FromPlayer)
                {
                    var hit = enemies.FirstOrDefault(e => !e.IsDead && e.X == nx && e.Y == ny);
                    if (hit != null)
                    {
                        hit.IsDead = true;
                        b.IsDead = true;
                        continue;
                    }
                }
                else
                {
                    // enemy bullet hits player
                    if (playerX == nx && playerY == ny)
                    {
                        playerHP -= 1;
                        b.IsDead = true;
                        continue;
                    }
                }

                // move bullet
                b.X = nx; b.Y = ny; b.LastMoveTime = DateTime.UtcNow;
            }

            // cleanup dead bullets to keep list small
            bullets.RemoveAll(bb => bb.IsDead);
        }

        private void UpdateEnemies()
        {
            foreach (var e in enemies.Where(en => !en.IsDead).ToList())
            {
                // move along path if any
                e.UpdateMovement();

                // basic line-of-sight check: same row or column, within 3 tiles, no walls between
                int dx = playerX - e.X; int dy = playerY - e.Y;
                bool canSee = false;
                Direction shootDir = Direction.None;
                if (dx == 0 && Math.Abs(dy) <= 3)
                {
                    // vertical check
                    int step = dy > 0 ? 1 : -1;
                    bool blocked = false;
                    for (int i = 1; i <= Math.Abs(dy); i++)
                    {
                        if (Tiles[e.Y + i * step, e.X] == TileType.outerWall || Tiles[e.Y + i * step, e.X] == TileType.innerwall) { blocked = true; break; }
                    }
                    if (!blocked) { canSee = true; shootDir = dy > 0 ? Direction.Down : Direction.Up; }
                }
                else if (dy == 0 && Math.Abs(dx) <= 3)
                {
                    // horizontal check
                    int step = dx > 0 ? 1 : -1;
                    bool blocked = false;
                    for (int i = 1; i <= Math.Abs(dx); i++)
                    {
                        if (Tiles[e.Y, e.X + i * step] == TileType.outerWall || Tiles[e.Y, e.X + i * step] == TileType.innerwall) { blocked = true; break; }
                    }
                    if (!blocked) { canSee = true; shootDir = dx > 0 ? Direction.Right : Direction.Left; }
                }

                if (canSee)
                {
                    // enemy faces player and shoots
                    e.Facing = shootDir;
                    bullets.Add(new Bullet(e.X, e.Y, shootDir, false));
                }
            }
        }
    }

    internal class Program
    {
        static void SetupConsole()
        {
            Console.CursorVisible = false;

            try
            {
                int w = Console.LargestWindowWidth;
                int h = Console.LargestWindowHeight;
                Console.SetBufferSize(w, h);
                Console.SetWindowSize(w, h);
            }
            catch { }
        }

        static void Main(string[] args)
        {
            SetupConsole(); // MUST be first

            while (true)
            {
                string path_start = @"C:\Users\Devin Balitaan\OneDrive\Desktop\code_assets\Start.txt";
                string start_1 = File.Exists(path_start)
                    ? File.ReadAllText(path_start)
                    : "-- START --";

                string path_exit = @"C:\Users\Devin Balitaan\OneDrive\Desktop\code_assets\Exit.txt";
                string exitText = File.Exists(path_exit)
                    ? File.ReadAllText(path_exit)
                    : "-- EXIT --";

                int index = 0;

                while (true)
                {
                    Console.Clear();
                    Console.WriteLine("w and s to move and enter to select\n");

                    string[] options = { start_1, exitText };

                    for (int i = 0; i < options.Length; i++)
                    {
                        string[] lines = options[i].Split('\n');
                        foreach (string line in lines)
                        {
                            string trimmed = line.TrimEnd();
                            int padding = Math.Max(0, (Console.WindowWidth - trimmed.Length) / 2);

                            if (i == index)
                            {
                                Console.ForegroundColor = ConsoleColor.Yellow;
                                Console.WriteLine(new string(' ', padding) + trimmed);
                                Console.ResetColor();
                            }
                            else
                            {
                                Console.WriteLine(new string(' ', padding) + trimmed);
                            }
                        }
                    }

                    var key = Console.ReadKey(true).Key;
                    if (key == ConsoleKey.W && index > 0) index--;
                    else if (key == ConsoleKey.S && index < options.Length - 1) index++;
                    else if (key == ConsoleKey.Enter) break;
                }

                Console.Clear();

                if (index == 0)
                {
                    Console.WriteLine("Game Starting...");
                    Thread.Sleep(500);
                    new Map(38, 155); // START GAME
                }
                else
                {
                    Console.WriteLine("Goodbye");
                    break;
                }
            }
        }
    }
}
