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

    class Program
    {
        static void WriteInternalServerError(HttpListenerResponse response, Exception ex)
        {
            Console.WriteLine($"Внутренняя ошибка: {ex.Message}");
            Console.WriteLine(ex.StackTrace);

            var errorResponse = new
            {
                error = "InternalServerError",
                message = "Произошла внутренняя ошибка сервера"
            };
            string json = JsonSerializer.Serialize(errorResponse);
            WriteJson(response, json, 500);
        }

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
            HttpListener listener = new HttpListener();
            listener.Prefixes.Add("http://localhost:5000/");
            listener.Start();

            Console.WriteLine("Сервер запущен: http://localhost:5000/");
            Console.WriteLine("Endpoint-ы:");
            Console.WriteLine("  GET /api/tasks");
            Console.WriteLine("  GET /api/tasks/{id}");
            Console.WriteLine("  POST /api/tasks (требуется JWT)");
            Console.WriteLine("  PUT /api/tasks/{id} (требуется JWT)");
            Console.WriteLine("  DELETE /api/tasks/{id} (требуется JWT)");
            Console.WriteLine("  POST /api/auth/register");
            Console.WriteLine("  POST /api/auth/login");
            Console.WriteLine("Для остановки нажмите Ctrl+C");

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

            Console.WriteLine($"{method} {path}");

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
                }
            }
            catch (Exception ex)
            {
                WriteInternalServerError(response, ex);
            }
        }


        static async Task HandleGetTasks(HttpListenerRequest request, HttpListenerResponse response)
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
        }

        static async Task HandleGetTaskById(HttpListenerRequest request, HttpListenerResponse response, int id)
        {
            var task = _tasks.FirstOrDefault(t => t.Id == id);
            if (task == null)
            {
                WriteError(response, 404, "Задача не найдена");
                return;
            }
            WriteSuccess(response, task);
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
                    return;
                }

                if (!ValidateJwtToken(token, out _))
                {
                    var errorResponse = new { error = "Unauthorized", message = "Невалидный или просроченный токен" };
                    string json = JsonSerializer.Serialize(errorResponse);
                    WriteJson(response, json, 401);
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
            }
            catch (Exception ex)
            {
                WriteInternalServerError(response, ex);
            }
        }

        static async Task HandleUpdateTask(HttpListenerRequest request, HttpListenerResponse response, int id)
        {
            string? token = ExtractTokenFromHeader(request);
            if (token == null)
            {
                var errorResponse = new { error = "Unauthorized", message = "Требуется авторизация" };
                string json = JsonSerializer.Serialize(errorResponse);
                WriteJson(response, json, 401);
                return;
            }

            if (!ValidateJwtToken(token, out _))
            {
                var errorResponse = new { error = "Unauthorized", message = "Невалидный или просроченный токен" };
                string json = JsonSerializer.Serialize(errorResponse);
                WriteJson(response, json, 401);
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
        }

        static async Task HandleDeleteTask(HttpListenerRequest request, HttpListenerResponse response, int id)
        {
            string? token = ExtractTokenFromHeader(request);
            if (token == null)
            {
                var errorResponse = new { error = "Unauthorized", message = "Требуется авторизация" };
                string json = JsonSerializer.Serialize(errorResponse);
                WriteJson(response, json, 401);
                return;
            }

            if (!ValidateJwtToken(token, out _))
            {
                var errorResponse = new { error = "Unauthorized", message = "Невалидный или просроченный токен" };
                string json = JsonSerializer.Serialize(errorResponse);
                WriteJson(response, json, 401);
                return;
            }

            var task = _tasks.FirstOrDefault(t => t.Id == id);
            if (task == null)
            {
                WriteError(response, 404, "Задача не найдена");
                return;
            }

            _tasks.Remove(task);
            WriteSuccess(response, new { message = "Задача удалена", id });
        }


        static async Task HandleRegister(HttpListenerRequest request, HttpListenerResponse response)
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
        }

        static async Task HandleLogin(HttpListenerRequest request, HttpListenerResponse response)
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
                error = "Ошибка валидации",
                errors = errors.Select(e => new { field = e.Field, message = e.Message })
            };
            string json = JsonSerializer.Serialize(errorResponse);
            WriteJson(response, json, 400);
        }
    }
}