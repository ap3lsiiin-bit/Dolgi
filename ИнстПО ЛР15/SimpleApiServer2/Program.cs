using System;
using System.Text;
using System.Text.Json;
using System.Net;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Linq;
using System.IO;
using System.Web;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.IdentityModel.Tokens;

namespace SimpleApiServer2
{

    public class TaskItem
    {
        public int Id { get; set; }
        public string Title { get; set; }
        public string? Description { get; set; }
        public bool IsCompleted { get; set; }
        public int Priority { get; set; }
    }

    public class CreateTaskRequest
    {
        public string? Title { get; set; }
        public string? Description { get; set; }
        public int? Priority { get; set; }
        public bool? IsCompleted { get; set; }
    }

    public class User
    {
        public int Id { get; set; }
        public string Email { get; set; }
        public string PasswordHash { get; set; }
        public string? Name { get; set; }
    }

    public class RegisterRequest
    {
        public string Email { get; set; }
        public string Password { get; set; }
        public string? Name { get; set; }
    }

    public class LoginRequest
    {
        public string Email { get; set; }
        public string Password { get; set; }
    }

    public class ValidationError
    {
        public string Field { get; set; }
        public string Message { get; set; }
    }

    public class AppConfig
    {
        public List<string> ListenUrls { get; set; } = new List<string>();
        public string LogLevel { get; set; } = "Information";
        public string LogFilePath { get; set; } = "logs/app.log";
    }


    public static class AppLogger
    {
        private static string _logLevel = "Information";
        private static string _logFilePath = null;
        private static readonly object _lock = new object();

        public static void Initialize(string logLevel, string logFilePath = null)
        {
            _logLevel = logLevel;
            _logFilePath = logFilePath;

            if (!string.IsNullOrEmpty(_logFilePath))
            {
                var directory = Path.GetDirectoryName(_logFilePath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }
            }
        }

        private static bool ShouldLog(string level)
        {
            var levels = new Dictionary<string, int>
            {
                { "Debug", 0 },
                { "Information", 1 },
                { "Warning", 2 },
                { "Error", 3 }
            };

            int currentLevel = levels.ContainsKey(_logLevel) ? levels[_logLevel] : 1;
            int messageLevel = levels.ContainsKey(level) ? levels[level] : 1;

            return messageLevel >= currentLevel;
        }

        private static void Write(string level, string message, Exception ex = null)
        {
            if (!ShouldLog(level)) return;

            string timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
            string logLine = ex != null
                ? $"[{timestamp}] [{level}] {message}: {ex.Message}\n{ex.StackTrace}"
                : $"[{timestamp}] [{level}] {message}";

            lock (_lock)
            {
                Console.WriteLine(logLine);

                if (!string.IsNullOrEmpty(_logFilePath))
                {
                    File.AppendAllText(_logFilePath, logLine + Environment.NewLine);
                }
            }
        }

        public static void LogDebug(string message) => Write("Debug", message);
        public static void LogInfo(string message) => Write("Information", message);
        public static void LogWarning(string message) => Write("Warning", message);
        public static void LogError(string message, Exception ex = null) => Write("Error", message, ex);
    }


    class Program
    {
        static List<TaskItem> _tasks = new List<TaskItem>
        {
            new TaskItem {Id = 1, Title = "Сделать лабораторную", IsCompleted = false, Priority = 2},
            new TaskItem {Id = 2, Title = "Проверить почту", IsCompleted = true, Priority = 1}
        };
        static int _nextId = 3;

        static List<User> _users = new List<User>();
        static int _nextUserId = 1;

        static readonly string JwtSecret = "mySuperSecretKey123!@#mySuperSecretKey123!@#";
        static readonly string JwtIssuer = "SimpleApiServer";
        static readonly string JwtAudience = "SimpleApiClient";
        static readonly int JwtExpiryMinutes = 60;

        static async Task Main(string[] args)
        {
            string configPath = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
            AppConfig config = new AppConfig();

            if (File.Exists(configPath))
            {
                string json = File.ReadAllText(configPath);
                config = JsonSerializer.Deserialize<AppConfig>(json) ?? config;
                Console.WriteLine($"Конфигурация загружена из {configPath}");
            }
            else
            {
                Console.WriteLine($"Файл конфигурации не найден: {configPath}");
                Console.WriteLine("Используются значения по умолчанию:");
                Console.WriteLine($"  ListenUrls: http://localhost:5000/");
                Console.WriteLine($"  LogLevel: Information");
                Console.WriteLine($"  LogFilePath: logs/app.log");
            }

            AppLogger.Initialize(config.LogLevel, config.LogFilePath);
            AppLogger.LogInfo("Логгер инициализирован");
            AppLogger.LogInfo($"Уровень логов: {config.LogLevel}");
            AppLogger.LogInfo($"Файл логов: {config.LogFilePath ?? "только консоль"}");

            HttpListener listener = new HttpListener();
            foreach (var url in config.ListenUrls)
            {
                listener.Prefixes.Add(url);
                AppLogger.LogInfo($"Добавлен префикс: {url}");
            }

            listener.Start();
            AppLogger.LogInfo($"Сервер запущен. Обработка запросов...");
            AppLogger.LogInfo("Endpoint-ы:");
            AppLogger.LogInfo("  GET /api/tasks");
            AppLogger.LogInfo("  GET /api/tasks/{id}");
            AppLogger.LogInfo("  POST /api/tasks (требуется JWT)");
            AppLogger.LogInfo("  PUT /api/tasks/{id} (требуется JWT)");
            AppLogger.LogInfo("  DELETE /api/tasks/{id} (требуется JWT)");
            AppLogger.LogInfo("  POST /api/auth/register");
            AppLogger.LogInfo("  POST /api/auth/login");
            AppLogger.LogInfo("Для остановки нажмите Ctrl+C");

            while (true)
            {
                HttpListenerContext context = await listener.GetContextAsync();
                _ = Task.Run(() => ProcessRequest(context));
            }
        }

        static async Task ProcessRequest(HttpListenerContext context)
        {
            HttpListenerRequest request = context.Request;
            HttpListenerResponse response = context.Response;

            string path = request.Url.AbsolutePath;
            string method = request.HttpMethod;

            AppLogger.LogInfo($"Входящий запрос: {method} {path}");

            try
            {
                if (path == "/api/tasks" && method == "GET")
                {
                    await HandleGetTasks(request, response);
                }
                else if (path.StartsWith("/api/tasks/") && method == "GET")
                {
                    string[] segments = path.Split('/');
                    if (segments.Length >= 4 && int.TryParse(segments[3], out int id))
                    {
                        await HandleGetTaskById(request, response, id);
                    }
                    else
                    {
                        WriteError(response, 400, "Неверный ID");
                        AppLogger.LogWarning($"Неверный ID в запросе GET: {path}");
                    }
                }
                else if (path == "/api/tasks" && method == "POST")
                {
                    await HandleCreateTask(request, response);
                }
                else if (path.StartsWith("/api/tasks/") && method == "PUT")
                {
                    string[] segments = path.Split('/');
                    if (segments.Length >= 4 && int.TryParse(segments[3], out int id))
                    {
                        await HandleUpdateTask(request, response, id);
                    }
                    else
                    {
                        WriteError(response, 400, "Неверный ID");
                        AppLogger.LogWarning($"Неверный ID в запросе PUT: {path}");
                    }
                }
                else if (path.StartsWith("/api/tasks/") && method == "DELETE")
                {
                    string[] segments = path.Split('/');
                    if (segments.Length >= 4 && int.TryParse(segments[3], out int id))
                    {
                        await HandleDeleteTask(request, response, id);
                    }
                    else
                    {
                        WriteError(response, 400, "Неверный ID");
                        AppLogger.LogWarning($"Неверный ID в запросе DELETE: {path}");
                    }
                }
                else if (path == "/api/auth/register" && method == "POST")
                {
                    await HandleRegister(request, response);
                }
                else if (path == "/api/auth/login" && method == "POST")
                {
                    await HandleLogin(request, response);
                }
                else
                {
                    WriteError(response, 404, "Endpoint не найден");
                    AppLogger.LogWarning($"Endpoint не найден: {method} {path}");
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError($"Ошибка обработки запроса {method} {path}", ex);
                WriteInternalServerError(response, ex);
            }
        }


        static async Task HandleGetTasks(HttpListenerRequest request, HttpListenerResponse response)
        {
            try
            {
                var query = HttpUtility.ParseQueryString(request.Url.Query);
                var tasks = _tasks.AsEnumerable();

                if (bool.TryParse(query["isCompleted"], out bool isCompleted))
                {
                    tasks = tasks.Where(t => t.IsCompleted == isCompleted);
                }

                string priority = query["priority"];
                if (!string.IsNullOrEmpty(priority))
                {
                    int priorityValue = priority.ToLower() switch
                    {
                        "high" => 3,
                        "medium" => 2,
                        "low" => 1,
                        _ => -1
                    };

                    if (priorityValue == -1 && int.TryParse(priority, out int parsedPriority))
                    {
                        priorityValue = parsedPriority;
                    }

                    if (priorityValue >= 1 && priorityValue <= 3)
                    {
                        tasks = tasks.Where(t => t.Priority == priorityValue);
                    }
                }

                string json = JsonSerializer.Serialize(tasks.ToList());
                WriteJson(response, json, 200);
                AppLogger.LogDebug($"GET /api/tasks - возвращено {tasks.Count()} задач");
            }
            catch (Exception ex)
            {
                AppLogger.LogError("Ошибка в HandleGetTasks", ex);
                WriteInternalServerError(response, ex);
            }
        }

        static async Task HandleGetTaskById(HttpListenerRequest request, HttpListenerResponse response, int id)
        {
            try
            {
                var task = _tasks.FirstOrDefault(t => t.Id == id);
                if (task == null)
                {
                    WriteError(response, 404, "Задача не найдена");
                    AppLogger.LogWarning($"Задача с id={id} не найдена");
                    return;
                }
                WriteSuccess(response, task);
            }
            catch (Exception ex)
            {
                AppLogger.LogError($"Ошибка в HandleGetTaskById для id={id}", ex);
                WriteInternalServerError(response, ex);
            }
        }

        static async Task HandleCreateTask(HttpListenerRequest request, HttpListenerResponse response)
        {
            try
            {
                string? token = ExtractTokenFromHeader(request);
                if (token == null)
                {
                    var errorResponse = new { error = "Unauthorized", message = "Требуется авторизация" };
                    string json = JsonSerializer.Serialize(errorResponse);
                    WriteJson(response, json, 401);
                    AppLogger.LogWarning("Попытка создания задачи без токена");
                    return;
                }

                if (!ValidateJwtToken(token, out _))
                {
                    var errorResponse = new { error = "Unauthorized", message = "Невалидный или просроченный токен" };
                    string json = JsonSerializer.Serialize(errorResponse);
                    WriteJson(response, json, 401);
                    AppLogger.LogWarning("Попытка создания задачи с невалидным токеном");
                    return;
                }

                string body = await ReadRequestBody(request);

                if (string.IsNullOrWhiteSpace(body))
                {
                    WriteValidationError(response, new List<ValidationError>
                    {
                        new ValidationError { Field = "body", Message = "Тело запроса не может быть пустым" }
                    });
                    return;
                }

                CreateTaskRequest? requestData;
                try
                {
                    requestData = JsonSerializer.Deserialize<CreateTaskRequest>(body);
                }
                catch (JsonException)
                {
                    WriteValidationError(response, new List<ValidationError>
                    {
                        new ValidationError { Field = "json", Message = "Некорректный JSON" }
                    });
                    AppLogger.LogWarning("Некорректный JSON в запросе создания задачи");
                    return;
                }

                if (requestData == null)
                {
                    WriteValidationError(response, new List<ValidationError>
                    {
                        new ValidationError { Field = "data", Message = "Не удалось распарсить данные" }
                    });
                    return;
                }

                var errors = new List<ValidationError>();

                if (string.IsNullOrWhiteSpace(requestData.Title))
                {
                    errors.Add(new ValidationError { Field = "Title", Message = "Название обязательно" });
                }
                else if (requestData.Title.Length > 200)
                {
                    errors.Add(new ValidationError { Field = "Title", Message = "Название не более 200 символов" });
                }

                if (requestData.Description != null && requestData.Description.Length > 500)
                {
                    errors.Add(new ValidationError { Field = "Description", Message = "Описание не более 500 символов" });
                }

                if (requestData.Priority.HasValue)
                {
                    if (requestData.Priority.Value < 1 || requestData.Priority.Value > 3)
                    {
                        errors.Add(new ValidationError { Field = "Priority", Message = "Приоритет должен быть от 1 до 3" });
                    }
                }

                if (errors.Count > 0)
                {
                    WriteValidationError(response, errors);
                    AppLogger.LogWarning($"Ошибка валидации при создании задачи: {errors.Count} ошибок");
                    return;
                }

                var newTask = new TaskItem
                {
                    Id = _nextId++,
                    Title = requestData.Title,
                    Description = requestData.Description,
                    IsCompleted = requestData.IsCompleted ?? false,
                    Priority = requestData.Priority ?? 2
                };

                _tasks.Add(newTask);

                response.Headers["Location"] = $"/api/tasks/{newTask.Id}";
                WriteSuccess(response, newTask, 201);
                AppLogger.LogInfo($"Создана новая задача: id={newTask.Id}, title={newTask.Title}");
            }
            catch (Exception ex)
            {
                AppLogger.LogError("Ошибка в HandleCreateTask", ex);
                WriteInternalServerError(response, ex);
            }
        }

        static async Task HandleUpdateTask(HttpListenerRequest request, HttpListenerResponse response, int id)
        {
            try
            {
                string? token = ExtractTokenFromHeader(request);
                if (token == null)
                {
                    var errorResponse = new { error = "Unauthorized", message = "Требуется авторизация" };
                    string json = JsonSerializer.Serialize(errorResponse);
                    WriteJson(response, json, 401);
                    AppLogger.LogWarning($"Попытка обновления задачи {id} без токена");
                    return;
                }

                if (!ValidateJwtToken(token, out _))
                {
                    var errorResponse = new { error = "Unauthorized", message = "Невалидный или просроченный токен" };
                    string json = JsonSerializer.Serialize(errorResponse);
                    WriteJson(response, json, 401);
                    AppLogger.LogWarning($"Попытка обновления задачи {id} с невалидным токеном");
                    return;
                }

                string body = await ReadRequestBody(request);

                if (string.IsNullOrWhiteSpace(body))
                {
                    WriteValidationError(response, new List<ValidationError>
                    {
                        new ValidationError { Field = "body", Message = "Тело запроса не может быть пустым" }
                    });
                    return;
                }

                CreateTaskRequest? requestData;
                try
                {
                    requestData = JsonSerializer.Deserialize<CreateTaskRequest>(body);
                }
                catch (JsonException)
                {
                    WriteValidationError(response, new List<ValidationError>
                    {
                        new ValidationError { Field = "json", Message = "Некорректный JSON" }
                    });
                    AppLogger.LogWarning($"Некорректный JSON в запросе обновления задачи {id}");
                    return;
                }

                if (requestData == null)
                {
                    WriteValidationError(response, new List<ValidationError>
                    {
                        new ValidationError { Field = "data", Message = "Не удалось распарсить данные" }
                    });
                    return;
                }

                var existingTask = _tasks.FirstOrDefault(t => t.Id == id);
                if (existingTask == null)
                {
                    WriteError(response, 404, "Задача не найдена");
                    AppLogger.LogWarning($"Задача с id={id} не найдена для обновления");
                    return;
                }

                var errors = new List<ValidationError>();

                if (requestData.Title != null)
                {
                    if (string.IsNullOrWhiteSpace(requestData.Title))
                    {
                        errors.Add(new ValidationError { Field = "Title", Message = "Название не может быть пустым" });
                    }
                    else if (requestData.Title.Length > 200)
                    {
                        errors.Add(new ValidationError { Field = "Title", Message = "Название не более 200 символов" });
                    }
                }

                if (requestData.Description != null && requestData.Description.Length > 500)
                {
                    errors.Add(new ValidationError { Field = "Description", Message = "Описание не более 500 символов" });
                }

                if (requestData.Priority.HasValue)
                {
                    if (requestData.Priority.Value < 1 || requestData.Priority.Value > 3)
                    {
                        errors.Add(new ValidationError { Field = "Priority", Message = "Приоритет должен быть от 1 до 3" });
                    }
                }

                if (errors.Count > 0)
                {
                    WriteValidationError(response, errors);
                    AppLogger.LogWarning($"Ошибка валидации при обновлении задачи {id}: {errors.Count} ошибок");
                    return;
                }

                if (!string.IsNullOrWhiteSpace(requestData.Title))
                    existingTask.Title = requestData.Title;

                if (requestData.Description != null)
                    existingTask.Description = requestData.Description;

                if (requestData.IsCompleted.HasValue)
                    existingTask.IsCompleted = requestData.IsCompleted.Value;

                if (requestData.Priority.HasValue)
                    existingTask.Priority = requestData.Priority.Value;

                WriteSuccess(response, existingTask);
                AppLogger.LogInfo($"Обновлена задача: id={id}");
            }
            catch (Exception ex)
            {
                AppLogger.LogError($"Ошибка в HandleUpdateTask для id={id}", ex);
                WriteInternalServerError(response, ex);
            }
        }

        static async Task HandleDeleteTask(HttpListenerRequest request, HttpListenerResponse response, int id)
        {
            try
            {
                string? token = ExtractTokenFromHeader(request);
                if (token == null)
                {
                    var errorResponse = new { error = "Unauthorized", message = "Требуется авторизация" };
                    string json = JsonSerializer.Serialize(errorResponse);
                    WriteJson(response, json, 401);
                    AppLogger.LogWarning($"Попытка удаления задачи {id} без токена");
                    return;
                }

                if (!ValidateJwtToken(token, out _))
                {
                    var errorResponse = new { error = "Unauthorized", message = "Невалидный или просроченный токен" };
                    string json = JsonSerializer.Serialize(errorResponse);
                    WriteJson(response, json, 401);
                    AppLogger.LogWarning($"Попытка удаления задачи {id} с невалидным токеном");
                    return;
                }

                var task = _tasks.FirstOrDefault(t => t.Id == id);
                if (task == null)
                {
                    WriteError(response, 404, "Задача не найдена");
                    AppLogger.LogWarning($"Задача с id={id} не найдена для удаления");
                    return;
                }

                _tasks.Remove(task);
                WriteSuccess(response, new { message = "Задача удалена", id });
                AppLogger.LogInfo($"Удалена задача: id={id}, title={task.Title}");
            }
            catch (Exception ex)
            {
                AppLogger.LogError($"Ошибка в HandleDeleteTask для id={id}", ex);
                WriteInternalServerError(response, ex);
            }
        }


        static async Task HandleRegister(HttpListenerRequest request, HttpListenerResponse response)
        {
            try
            {
                string body = await ReadRequestBody(request);

                if (string.IsNullOrWhiteSpace(body))
                {
                    WriteError(response, 400, "Тело запроса не может быть пустым");
                    return;
                }

                RegisterRequest? registerData;
                try
                {
                    registerData = JsonSerializer.Deserialize<RegisterRequest>(body);
                }
                catch (JsonException)
                {
                    WriteError(response, 400, "Некорректный JSON");
                    return;
                }

                if (registerData == null)
                {
                    WriteError(response, 400, "Неверные данные");
                    return;
                }

                var errors = new List<ValidationError>();

                if (string.IsNullOrWhiteSpace(registerData.Email))
                {
                    errors.Add(new ValidationError { Field = "Email", Message = "Email обязателен" });
                }
                else if (!registerData.Email.Contains("@"))
                {
                    errors.Add(new ValidationError { Field = "Email", Message = "Некорректный email" });
                }

                if (string.IsNullOrWhiteSpace(registerData.Password))
                {
                    errors.Add(new ValidationError { Field = "Password", Message = "Пароль обязателен" });
                }
                else if (registerData.Password.Length < 6)
                {
                    errors.Add(new ValidationError { Field = "Password", Message = "Пароль должен быть не менее 6 символов" });
                }

                if (_users.Any(u => u.Email == registerData.Email))
                {
                    errors.Add(new ValidationError { Field = "Email", Message = "Пользователь с таким email уже существует" });
                }

                if (errors.Count > 0)
                {
                    WriteValidationError(response, errors);
                    AppLogger.LogWarning($"Ошибка валидации регистрации для {registerData.Email}");
                    return;
                }

                var newUser = new User
                {
                    Id = _nextUserId++,
                    Email = registerData.Email,
                    PasswordHash = HashPassword(registerData.Password),
                    Name = registerData.Name
                };

                _users.Add(newUser);

                string token = GenerateJwtToken(newUser);

                var result = new
                {
                    token = token,
                    email = newUser.Email,
                    expiresAt = DateTime.UtcNow.AddMinutes(JwtExpiryMinutes),
                    name = newUser.Name
                };

                WriteSuccess(response, result, 201);
                AppLogger.LogInfo($"Зарегистрирован новый пользователь: {newUser.Email}");
            }
            catch (Exception ex)
            {
                AppLogger.LogError("Ошибка в HandleRegister", ex);
                WriteInternalServerError(response, ex);
            }
        }

        static async Task HandleLogin(HttpListenerRequest request, HttpListenerResponse response)
        {
            try
            {
                string body = await ReadRequestBody(request);

                if (string.IsNullOrWhiteSpace(body))
                {
                    WriteError(response, 400, "Тело запроса не может быть пустым");
                    return;
                }

                LoginRequest? loginData;
                try
                {
                    loginData = JsonSerializer.Deserialize<LoginRequest>(body);
                }
                catch (JsonException)
                {
                    WriteError(response, 400, "Некорректный JSON");
                    return;
                }

                if (loginData == null || string.IsNullOrWhiteSpace(loginData.Email) || string.IsNullOrWhiteSpace(loginData.Password))
                {
                    WriteError(response, 400, "Email и пароль обязательны");
                    return;
                }

                var user = _users.FirstOrDefault(u => u.Email == loginData.Email);
                if (user == null || !VerifyPassword(loginData.Password, user.PasswordHash))
                {
                    var errorResponse = new { error = "Unauthorized", message = "Неверный email или пароль" };
                    string json = JsonSerializer.Serialize(errorResponse);
                    WriteJson(response, json, 401);
                    AppLogger.LogWarning($"Неудачная попытка входа: {loginData.Email}");
                    return;
                }

                string token = GenerateJwtToken(user);

                var result = new
                {
                    token = token,
                    email = user.Email,
                    expiresAt = DateTime.UtcNow.AddMinutes(JwtExpiryMinutes),
                    name = user.Name
                };

                WriteSuccess(response, result, 200);
                AppLogger.LogInfo($"Пользователь вошёл в систему: {user.Email}");
            }
            catch (Exception ex)
            {
                AppLogger.LogError("Ошибка в HandleLogin", ex);
                WriteInternalServerError(response, ex);
            }
        }


        static string GenerateJwtToken(User user)
        {
            var securityKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(JwtSecret));
            var credentials = new SigningCredentials(securityKey, SecurityAlgorithms.HmacSha256);

            var claims = new[]
            {
                new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                new Claim(JwtRegisteredClaimNames.Email, user.Email),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
                new Claim("userId", user.Id.ToString())
            };

            var token = new JwtSecurityToken(
                issuer: JwtIssuer,
                audience: JwtAudience,
                claims: claims,
                expires: DateTime.UtcNow.AddMinutes(JwtExpiryMinutes),
                signingCredentials: credentials
            );

            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        static bool ValidateJwtToken(string token, out JwtSecurityToken validatedToken)
        {
            validatedToken = null;
            try
            {
                var tokenHandler = new JwtSecurityTokenHandler();
                var validationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = JwtIssuer,
                    ValidateAudience = true,
                    ValidAudience = JwtAudience,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(JwtSecret)),
                    ClockSkew = TimeSpan.Zero
                };

                var principal = tokenHandler.ValidateToken(token, validationParameters, out SecurityToken validated);
                validatedToken = (JwtSecurityToken)validated;
                return true;
            }
            catch
            {
                return false;
            }
        }

        static int? GetUserIdFromToken(string token)
        {
            if (ValidateJwtToken(token, out JwtSecurityToken validatedToken))
            {
                var userIdClaim = validatedToken.Claims.FirstOrDefault(c => c.Type == "userId");
                if (userIdClaim != null && int.TryParse(userIdClaim.Value, out int userId))
                {
                    return userId;
                }
            }
            return null;
        }

        static string? ExtractTokenFromHeader(HttpListenerRequest request)
        {
            string authHeader = request.Headers["Authorization"];
            if (string.IsNullOrEmpty(authHeader))
                return null;

            if (authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                return authHeader.Substring("Bearer ".Length).Trim();
            }

            return null;
        }


        static string HashPassword(string password)
        {
            return BCrypt.Net.BCrypt.HashPassword(password);
        }

        static bool VerifyPassword(string password, string hash)
        {
            return BCrypt.Net.BCrypt.Verify(password, hash);
        }


        static async Task<string> ReadRequestBody(HttpListenerRequest request)
        {
            if (!request.HasEntityBody)
                return string.Empty;

            using var reader = new StreamReader(request.InputStream, request.ContentEncoding);
            return await reader.ReadToEndAsync();
        }

        static void WriteJson(HttpListenerResponse response, string json, int statusCode)
        {
            byte[] buffer = Encoding.UTF8.GetBytes(json);
            response.StatusCode = statusCode;
            response.ContentType = "application/json; charset=utf-8";
            response.ContentLength64 = buffer.Length;
            response.OutputStream.Write(buffer, 0, buffer.Length);
            response.Close();
        }

        static void WriteSuccess(HttpListenerResponse response, object data, int statusCode = 200)
        {
            var result = new
            {
                success = true,
                data = data
            };
            string json = JsonSerializer.Serialize(result);
            WriteJson(response, json, statusCode);
        }

        static void WriteError(HttpListenerResponse response, int statusCode, string message)
        {
            var result = new
            {
                success = false,
                error = message
            };
            string json = JsonSerializer.Serialize(result);
            WriteJson(response, json, statusCode);
        }

        static void WriteValidationError(HttpListenerResponse response, List<ValidationError> errors)
        {
            var errorResponse = new
            {
                success = false,
                error = "Ошибка валидации",
                errors = errors.Select(e => new { field = e.Field, message = e.Message })
            };
            string json = JsonSerializer.Serialize(errorResponse);
            WriteJson(response, json, 400);
        }

        static void WriteInternalServerError(HttpListenerResponse response, Exception ex)
        {
            var errorResponse = new
            {
                success = false,
                error = "InternalServerError",
                message = "Произошла внутренняя ошибка сервера"
            };
            string json = JsonSerializer.Serialize(errorResponse);
            WriteJson(response, json, 500);
        }
    }
}