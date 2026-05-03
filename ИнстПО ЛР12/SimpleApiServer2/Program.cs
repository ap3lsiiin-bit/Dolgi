using System;
using System.Text;
using System.Text.Json;
using System.Net;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Linq;
using System.IO;
using System.Web;

namespace SimpleApiServer2
{
    public class CreateTaskRequest
    {
        public string? Title { get; set; }
        public string? Description { get; set; }
        public int? Priority { get; set; }
        public bool? IsCompleted { get; set; }
    }
    class Program
    {
        public class ValidationError
        {
            public string Field { get; set; }
            public string Message { get; set; }
        }
        public class TaskItem
        {
            public int Id { get; set; }
            public string Title { get; set; }
            public string? Description { get; set; }
            public bool IsCompleted { get; set; }

            public int Priority { get; set; }
        }
        static List<TaskItem> _tasks = new List<TaskItem>
        {
            new TaskItem {Id = 1, Title = "Сделать лабораторную", IsCompleted = false, Priority = 2},
            new TaskItem {Id = 2, Title = "Проверить почту", IsCompleted = true, Priority = 1}
        };
        static int _nextId = 3;
        static async Task Main(string[] args)
        {
            HttpListener listener = new HttpListener();
            listener.Prefixes.Add("http://localhost:5000/");
            listener.Start();

            Console.WriteLine("Сервер запущен: http://localhost:5000/");
            Console.WriteLine("Endpoint-ы: GET/POST /api/tasks, GET/PUT/DELETE /api/tasks/{id}");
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
                else
                {
                    WriteError(response, 400, "EndPoint не найден");
                }

            }
            catch (Exception ex)
            {
                Console.WriteLine($"Ошибка: {ex.Message}");
                WriteError(response, 500, "Внутренняя ошибка сервера");
            }
        }

        static async Task HandleGetTasks(HttpListenerRequest request, HttpListenerResponse response)
        {
            var query = System.Web.HttpUtility.ParseQueryString(request.Url.Query);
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

                if(priorityValue == -1 && int.TryParse(priority, out int parsedPriority))
                {
                    priorityValue = parsedPriority;
                }

                if(priorityValue >= 1 && priorityValue <= 3)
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

        static async Task HandleUpdateTask(HttpListenerRequest request, HttpListenerResponse response, int id)
        {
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

        static async Task HandleDeleteTask(HttpListenerRequest request, HttpListenerResponse response, int id)
        {
            var task = _tasks.FirstOrDefault(t => t.Id == id);
            if (task == null)
            {
                WriteError(response, 404, "Задача не найдена");
                return;
            }

            _tasks.Remove(task);
            WriteSuccess(response, new { message = "Задача удалена", id });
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
    }
}