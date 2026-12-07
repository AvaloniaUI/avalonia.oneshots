using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RelayDesk.Models;

public class Entry(string key, string value)
{
    public string Key { get; set; } = key;
    public string Value { get; set; } = value;
    public bool Enabled { get; set; } = true;

    public Entry Clone() => new(Key, Value) { Enabled = Enabled };
}

public sealed class Request(
    string collection,
    string name,
    string method,
    string path,
    string body = ""
)
{
    public string Collection { get; } = collection;
    public string Name { get; set; } = name;
    public string Method { get; set; } = method;
    public string Url { get; set; } = "{{base_url}}" + path;
    public string Body { get; set; } = body;
    public string Format { get; set; } = "JSON";
    public string Auth { get; set; } = "Bearer token";
    public string Credential { get; set; } = "{{token}}";
    public string Scenario { get; set; } = "Automatic";
    public List<Entry> Headers { get; set; } =
    [new("Accept", "application/json"), new("X-Client", "relaydesk")];
    public List<Entry> Params { get; set; } = [];
    public Reply? Response { get; set; }

    public Request Snapshot() =>
        new(Collection, Name, Method, "", Body)
        {
            Url = Url,
            Format = Format,
            Auth = Auth,
            Credential = Credential,
            Scenario = Scenario,
            Params = Params.Select(p => p.Clone()).ToList(),
            Headers = Headers.Select(p => p.Clone()).ToList(),
            Response = Response,
        };
}

public sealed class ApiEnvironment(string name, string slug)
{
    public string Name { get; set; } = name;
    public List<Entry> Variables { get; } =
    [
        new("base_url", $"https://{slug}.relay.local"),
        new("token", $"sim_{slug}_7e92"),
        new("customer_id", "cus_84f2a1"),
    ];

    public string Expand(string s)
    {
        foreach (var p in Variables.Where(p => p.Enabled && p.Key.Length > 0))
            s = s.Replace("{{" + p.Key + "}}", p.Value);
        return s;
    }

    public List<JsonObject> Payments { get; } = [];
    public List<JsonObject> Orders { get; } = [];
}

public sealed record Reply(
    int Code,
    string Status,
    string Json,
    int[] Stages,
    DateTime Time,
    string Env,
    string Address,
    List<Entry> Headers
)
{
    public int Duration => Stages.Sum();
    public int Bytes => Encoding.UTF8.GetByteCount(Json);
}

public sealed record Exchange(Request Request, Reply Reply);

public sealed record Delivery(DateTime Time, int Code, int Duration);

public sealed record Hook(
    string Id,
    string Event,
    string Path,
    string Json,
    DateTime Time,
    List<Delivery> Deliveries
);

public sealed class Workspace
{
    public List<Request> Requests { get; } =
    [
        new(
            "Payments",
            "Create payment",
            "POST",
            "/v1/payments",
            """
            {
              "amount": 4900,
              "currency": "usd",
              "customer": "{{customer_id}}",
              "description": "Pro plan subscription",
              "capture": true,
              "metadata": {
                "order_id": "ord_1042",
                "source": "checkout"
              }
            }
            """
        ),
        new("Payments", "List payments", "GET", "/v1/payments"),
        new("Payments", "Get payment", "GET", "/v1/payments/pay_8f2c04"),
        new(
            "Payments",
            "Refund payment",
            "POST",
            "/v1/payments/pay_8f2c04/refunds",
            """{"reason":"requested_by_customer"}"""
        ),
        new(
            "Authentication",
            "Issue token",
            "POST",
            "/auth/token",
            """{"client_id":"relaydesk","grant_type":"client_credentials"}"""
        ),
        new("Authentication", "Inspect session", "GET", "/auth/session"),
        new("Authentication", "Revoke session", "DELETE", "/auth/session"),
        new("Weather", "Current weather", "GET", "/weather/current"),
        new("Weather", "Daily forecast", "GET", "/weather/forecast"),
        new("Commerce", "List products", "GET", "/v1/products"),
        new("Commerce", "Create order", "POST", "/v1/orders", """{"sku":"KB-75","quantity":1}"""),
        new("Commerce", "List orders", "GET", "/v1/orders"),
        new("Commerce", "Update order note", "PATCH", "/v1/orders/ord_1042", "Leave at reception")
        {
            Format = "Text",
        },
    ];
    public List<ApiEnvironment> Environments { get; } =
    [new("Development", "dev"), new("Staging", "staging"), new("Production", "api")];
    public List<Exchange> History { get; } = [];
    public List<Hook> Hooks { get; } = [];
    private int sequence = 0x8f2c03;
    private int hookSequence;
    private readonly HashSet<(ApiEnvironment, string)> revoked = [];

    public static string Pretty(JsonNode node)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
            node.WriteTo(writer);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public Workspace()
    {
        Requests[1].Params.Add(new("limit", "10"));
        foreach (var r in Requests.Where(r => r.Collection == "Weather"))
            r.Params.Add(new("city", "Lisbon"));
        Requests[4].Auth = "No auth";
        foreach (var item in Environments)
            item.Orders.Add(
                new JsonObject
                {
                    ["id"] = "ord_1042",
                    ["sku"] = "KB-75",
                    ["quantity"] = 1,
                    ["status"] = "confirmed",
                    ["note"] = "",
                }
            );
        var env = Environments[0];
        foreach (var r in new[] { Requests[9], Requests[7], Requests[4], Requests[0] })
        {
            var reply = Run(r, env, DateTime.Now.AddMinutes(-8 + History.Count * 2), true);
            Remember(r, reply);
        }
        for (int i = 5; i >= 0; i--)
            Incoming(DateTime.Now.AddSeconds(-i * 23 - 4));
    }

    public void Remember(Request r, Reply reply)
    {
        r.Response = reply;
        History.Insert(0, new(r.Snapshot(), reply));
        if (History.Count > 100)
            History.RemoveAt(100);
    }

    public Reply Run(Request request, ApiEnvironment env, DateTime now, bool seed = false)
    {
        var address = env.Expand(request.Url.Trim());
        var args = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var pairs = request.Params.Where(p => p.Enabled && !string.IsNullOrWhiteSpace(p.Key));
        foreach (var p in pairs)
            address +=
                (address.Contains('?') ? "&" : "?")
                + Uri.EscapeDataString(env.Expand(p.Key))
                + "="
                + Uri.EscapeDataString(env.Expand(p.Value));
        var stages = seed
            ? new[] { 12, 24, 38, 151, 23 }
            : new[]
            {
                Random.Shared.Next(4, 22),
                Random.Shared.Next(12, 44),
                Random.Shared.Next(18, 59),
                Random.Shared.Next(66, 260),
                Random.Shared.Next(7, 35),
            };
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in request.Headers.Where(p => p.Enabled && p.Key.Length > 0))
            headers[env.Expand(p.Key)] = env.Expand(p.Value);
        var id = "req_" + (++sequence).ToString("x6");
        Reply Result(int code, JsonNode data)
        {
            var text = Pretty(data);
            var description = code switch
            {
                200 => "OK",
                201 => "Created",
                400 => "Bad Request",
                401 => "Unauthorized",
                404 => "Not Found",
                405 => "Method Not Allowed",
                422 => "Unprocessable Entity",
                503 => "Service Unavailable",
                _ => "Internal Server Error",
            };
            return new(
                code,
                description,
                text,
                stages,
                now,
                env.Name,
                address,
                [
                    new("content-type", "application/json; charset=utf-8"),
                    new("content-length", Encoding.UTF8.GetByteCount(text).ToString()),
                    new("x-request-id", id),
                    new("x-environment", env.Name.ToLowerInvariant()),
                    new("x-client", headers.GetValueOrDefault("X-Client", "local")),
                    new("server", "relay-simulator/1.0"),
                    new("date", now.ToUniversalTime().ToString("R")),
                ]
            );
        }
        Reply Error(int code, string message) =>
            Result(
                code,
                new JsonObject
                {
                    ["error"] = new JsonObject
                    {
                        ["code"] = code,
                        ["message"] = message,
                        ["request_id"] = id,
                    },
                }
            );
        if (
            !Uri.TryCreate(address, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https")
            || address.Contains("{{")
        )
            return Error(400, "Enter an HTTP URL and resolve all environment variables.");
        foreach (var p in ParsePairs(uri.Query.TrimStart('?')))
            args[p.Key] = p.Value;
        var path = uri.AbsolutePath.TrimEnd('/');
        var method = request.Method;
        if (
            request.Scenario == "Server failure"
            || headers.GetValueOrDefault("X-Simulate-Status") == "503"
        )
            return Error(503, "The simulated upstream service is temporarily unavailable.");
        if (request.Scenario == "Validation error")
            return Error(422, "The simulated service rejected the request payload.");
        var token = env.Expand("{{token}}");
        if (request.Auth == "Bearer token")
            headers["Authorization"] = "Bearer " + env.Expand(request.Credential);
        if (request.Auth == "API key")
            headers["X-API-Key"] = env.Expand(request.Credential);
        var authorization = headers.GetValueOrDefault("Authorization", "");
        var supplied = authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? authorization[7..]
            : headers.GetValueOrDefault("X-API-Key", "");
        if (
            path != "/auth/token"
            && !path.StartsWith("/weather/")
            && (
                string.IsNullOrEmpty(token)
                || supplied != token
                || revoked.Contains((env, supplied))
            )
        )
            return Error(401, "A valid environment credential is required.");
        JsonNode? body = null;
        var input = env.Expand(request.Body);
        if (
            method is "POST" or "PUT" or "PATCH"
            && request.Format != "None"
            && input.Trim().Length > 0
        )
        {
            try
            {
                if (request.Format == "JSON")
                    body = JsonNode.Parse(input);
                else if (request.Format == "Form")
                {
                    var form = new JsonObject();
                    foreach (var p in ParsePairs(input))
                        form[p.Key] = p.Value;
                    body = form;
                }
                else
                    body = new JsonObject { ["description"] = input };
            }
            catch (JsonException)
            {
                return Error(400, "Request body contains invalid JSON.");
            }
        }
        var obj = body as JsonObject ?? new JsonObject();
        string Field(string key, string fallback = "") => obj[key]?.ToString() ?? fallback;
        JsonArray List(IEnumerable<JsonObject> rows) =>
            new(rows.Select(x => x.DeepClone()).ToArray());
        if (path == "/v1/payments" && method == "POST")
        {
            if (
                !int.TryParse(Field("amount"), out int amount)
                || amount < 1
                || Field("currency").Length != 3
            )
                return Error(422, "Provide a positive integer amount and a three-letter currency.");
            var payment = new JsonObject
            {
                ["id"] = seed ? "pay_8f2c04" : "pay_" + sequence.ToString("x6"),
                ["object"] = "payment",
                ["status"] = "succeeded",
                ["amount"] = amount,
                ["currency"] = Field("currency").ToLowerInvariant(),
                ["customer"] = Field("customer", "guest"),
                ["captured"] = !Field("capture", "true")
                    .Equals("false", StringComparison.OrdinalIgnoreCase),
                ["description"] = Field("description"),
                ["metadata"] = obj["metadata"]?.DeepClone() ?? new JsonObject(),
                ["created_at"] = now.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ"),
            };
            env.Payments.Insert(0, payment);
            return Result(201, payment);
        }
        if (path == "/v1/payments" && method == "GET")
        {
            int limit = int.TryParse(args.GetValueOrDefault("limit", "10"), out int n)
                ? Math.Clamp(n, 0, 100)
                : 10;
            return Result(
                200,
                new JsonObject
                {
                    ["object"] = "list",
                    ["data"] = List(env.Payments.Take(limit)),
                    ["total"] = env.Payments.Count,
                }
            );
        }
        if (path.StartsWith("/v1/payments/"))
        {
            var parts = path.Split('/');
            var payment = env.Payments.FirstOrDefault(p => p["id"]?.ToString() == parts[3]);
            if (payment == null)
                return Error(404, "Payment does not exist in this environment.");
            if (parts.Length == 4 && method == "GET")
                return Result(200, payment);
            if (parts.Length == 5 && parts[4] == "refunds" && method == "POST")
            {
                if (payment["status"]?.ToString() == "refunded")
                    return Error(422, "This payment was already refunded.");
                payment["status"] = "refunded";
                return Result(
                    201,
                    new JsonObject
                    {
                        ["id"] = "ref_" + sequence.ToString("x6"),
                        ["payment"] = parts[3],
                        ["status"] = "succeeded",
                        ["amount"] = payment["amount"]?.DeepClone(),
                    }
                );
            }
        }
        if (path == "/auth/token" && method == "POST")
        {
            if (Field("client_id") == "" || Field("grant_type") != "client_credentials")
                return Error(422, "Expected client_id and client_credentials grant_type.");
            revoked.Remove((env, token));
            return Result(
                200,
                new JsonObject
                {
                    ["access_token"] = token,
                    ["token_type"] = "Bearer",
                    ["expires_in"] = 3600,
                }
            );
        }
        if (path == "/auth/session" && method is "GET" or "DELETE")
        {
            if (method == "DELETE")
                revoked.Add((env, token));
            return Result(
                200,
                new JsonObject
                {
                    ["environment"] = env.Name,
                    ["active"] = method == "GET",
                    ["scope"] = "payments orders",
                }
            );
        }
        if (path is "/weather/current" or "/weather/forecast" && method == "GET")
        {
            string city = args.GetValueOrDefault("city", "Lisbon");
            if (string.IsNullOrWhiteSpace(city))
                return Error(422, "City cannot be empty.");
            var weather = new JsonObject
            {
                ["city"] = city,
                ["temperature_c"] = 14 + city.Length % 9,
                ["condition"] = "partly_cloudy",
                ["wind_kph"] = 12,
            };
            if (path.EndsWith("forecast"))
                weather["daily"] = new JsonArray(18, 20, 19, 17, 16);
            return Result(200, weather);
        }
        if (path == "/v1/products" && method == "GET")
            return Result(
                200,
                new JsonObject
                {
                    ["data"] = new JsonArray(
                        new JsonObject
                        {
                            ["sku"] = "KB-75",
                            ["name"] = "Studio keyboard",
                            ["price"] = 12900,
                        },
                        new JsonObject
                        {
                            ["sku"] = "DK-02",
                            ["name"] = "Desktop dock",
                            ["price"] = 7900,
                        }
                    ),
                }
            );
        if (path == "/v1/orders" && method == "GET")
            return Result(200, new JsonObject { ["data"] = List(env.Orders) });
        if (path.StartsWith("/v1/orders/") && method is "PATCH" or "PUT")
        {
            var order = env.Orders.FirstOrDefault(o =>
                o["id"]?.ToString() == path.Split('/').Last()
            );
            if (order == null)
                return Error(404, "Order does not exist in this environment.");
            string note = Field("note", Field("description"));
            if (note.Trim().Length == 0)
                return Error(422, "Provide an order note.");
            order["note"] = note;
            return Result(200, order);
        }
        if (path == "/v1/orders" && method == "POST")
        {
            if (
                Field("sku") is not ("KB-75" or "DK-02")
                || !int.TryParse(Field("quantity"), out int qty)
                || qty < 1
            )
                return Error(422, "Specify a catalog SKU and a positive quantity.");
            var order = new JsonObject
            {
                ["id"] = "ord_" + sequence.ToString("x6"),
                ["sku"] = Field("sku"),
                ["quantity"] = qty,
                ["status"] = "confirmed",
            };
            env.Orders.Insert(0, order);
            return Result(201, order);
        }
        return Requests.Any(r => r.Url == "{{base_url}}" + path)
            ? Error(405, "This method is unavailable for the endpoint.")
            : Error(404, "No simulated route matches the request.");
    }

    private static IEnumerable<KeyValuePair<string, string>> ParsePairs(string query)
    {
        foreach (var piece in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = piece.Split('=', 2);
            yield return new(
                Uri.UnescapeDataString(p[0].Replace('+', ' ')),
                p.Length == 2 ? Uri.UnescapeDataString(p[1].Replace('+', ' ')) : ""
            );
        }
    }

    public Hook Incoming(DateTime now, string? name = null, JsonNode? data = null)
    {
        var i = ++hookSequence;
        name ??= new[]
        {
            "payment.succeeded",
            "order.created",
            "payment.refunded",
            "session.created",
            "payment.succeeded",
        }[i % 5];
        string path = "/hooks/" + name.Split('.')[0] + "s";
        var id = "evt_" + (0x43ac01 + i).ToString("x6");
        var payload = new JsonObject
        {
            ["id"] = id,
            ["type"] = name,
            ["created"] = now.ToUniversalTime().ToString("O"),
            ["data"] = data?.DeepClone()
                ?? new JsonObject
                {
                    ["id"] = name.Split('.')[0] + "_" + (i + 1042),
                    ["livemode"] = false,
                },
        };
        var hook = new Hook(id, name, path, Pretty(payload), now, []);
        hook.Deliveries.Add(Receive(hook, now, transientFailure: i % 7 == 0));
        Hooks.Insert(0, hook);
        if (Hooks.Count > 100)
            Hooks.RemoveAt(100);
        return hook;
    }

    private static Delivery Receive(Hook hook, DateTime time, bool transientFailure = false)
    {
        var payload = JsonNode.Parse(hook.Json);
        var type = payload?["type"]?.ToString() ?? "";
        string route = "/hooks/" + type.Split('.')[0] + "s";
        int status =
            hook.Path != route ? 404
            : payload?["id"]?.ToString() != hook.Id || payload?["data"] == null ? 422
            : transientFailure ? 503
            : 200;
        return new Delivery(time, status, Random.Shared.Next(32, 159));
    }

    public static async Task ReplayAsync(Hook hook)
    {
        var attempt = Receive(hook, DateTime.Now);
        await Task.Delay(attempt.Duration);
        hook.Deliveries.Add(attempt);
    }
}
