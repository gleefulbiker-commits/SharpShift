# HttpWebRequest Remediation Guide

## Overview

`HttpWebRequest`, `HttpWebResponse`, `WebRequest`, and `WebResponse` are legacy networking APIs. Modern .NET applications should use `HttpClient`, which provides improved performance, better async support, cleaner code, dependency injection integration, and modern resiliency capabilities.

## Why Remediate?

Benefits of migrating to `HttpClient` include:

- Improved asynchronous programming support
- Better connection pooling and resource management
- Integration with dependency injection
- Support for `IHttpClientFactory`
- Easier implementation of retry and resiliency policies
- Better compatibility with modern authentication approaches
- Improved support for cloud-native applications

---

## Assessment Severity

| Scenario | Priority |
|-----------|------------|
| Application remaining on .NET Framework | Low |
| Migration to .NET 6+ | High |
| New application development | Critical |
| High-volume API communication | Critical |

---

## Detection Criteria

Flag occurrences of:

```csharp
HttpWebRequest
HttpWebResponse
WebRequest
WebResponse
```

Also identify related legacy APIs:

```csharp
WebClient
ServicePointManager
ServicePoint
```

---

## Remediation Steps

### 1. Inventory Usage

Capture:

- Target endpoints
- HTTP methods used
- Authentication mechanisms
- Custom headers
- Timeout requirements
- Proxy settings
- Certificate handling
- Upload/download streaming behavior

---

### 2. Replace Request Creation

#### Before

```csharp
var request =
    (HttpWebRequest)WebRequest.Create(url);

request.Method = "GET";
```

#### After

```csharp
var client = new HttpClient();

var response =
    await client.GetAsync(url);
```

---

### 3. Replace POST Operations

#### Before

```csharp
var request =
    (HttpWebRequest)WebRequest.Create(url);

request.Method = "POST";

using (var stream = request.GetRequestStream())
{
    stream.Write(data, 0, data.Length);
}
```

#### After

```csharp
var content =
    new StringContent(
        json,
        Encoding.UTF8,
        "application/json");

var response =
    await client.PostAsync(url, content);
```

---

### 4. Replace Response Handling

#### Before

```csharp
var response =
    (HttpWebResponse)request.GetResponse();

using (var reader =
    new StreamReader(response.GetResponseStream()))
{
    return reader.ReadToEnd();
}
```

#### After

```csharp
var response =
    await client.GetAsync(url);

response.EnsureSuccessStatusCode();

var content =
    await response.Content.ReadAsStringAsync();
```

---

### 5. Convert Synchronous Operations to Async

Legacy methods:

```csharp
GetResponse()
GetRequestStream()
ReadToEnd()
```

Modern equivalents:

```csharp
await GetAsync()
await PostAsync()
await ReadAsStringAsync()
```

Converting these operations improves scalability and responsiveness.

---

### 6. Implement IHttpClientFactory

For ASP.NET Core and modern .NET:

```csharp
services.AddHttpClient<IMyApiClient, MyApiClient>();
```

Avoid creating many instances using:

```csharp
new HttpClient()
```

Benefits include:

- Connection reuse
- DNS refresh handling
- Centralized configuration
- Retry and resiliency policies
- Logging and diagnostics support

---

### 7. Centralize Configuration

#### Before

```csharp
request.Timeout = 30000;
```

#### After

```csharp
services.AddHttpClient("ApiClient",
    client =>
    {
        client.Timeout =
            TimeSpan.FromSeconds(30);
    });
```

---

### 8. Modernize Authentication

Review usage of:

```csharp
request.Credentials
CredentialCache
NetworkCredential
```

Consider migration to:

- OAuth 2.0
- Microsoft Entra ID
- JWT Bearer Tokens
- Managed Identity
- API Key authentication

---

### 9. Review Certificate Validation Logic

Identify:

```csharp
ServicePointManager.ServerCertificateValidationCallback
```

Particular attention should be paid to patterns such as:

```csharp
return true;
```

which disable certificate validation and create significant security risks.

---

### 10. Review ServicePointManager Usage

Legacy applications commonly modify:

```csharp
ServicePointManager.SecurityProtocol
ServicePointManager.Expect100Continue
ServicePointManager.DefaultConnectionLimit
```

Modern implementations should use:

```csharp
SocketsHttpHandler
HttpClientHandler
```

where custom networking behavior is required.

---

## Legacy to Modern API Mapping

| Legacy API | Modern Replacement |
|------------|-------------------|
| HttpWebRequest | HttpClient |
| HttpWebResponse | HttpResponseMessage |
| WebRequest | HttpClient |
| WebResponse | HttpResponseMessage |
| WebClient | HttpClient |
| GetResponse() | GetAsync() |
| GetRequestStream() | StringContent / StreamContent |
| ReadToEnd() | ReadAsStringAsync() |

---

## SharpShift Assessment Metadata

### Rule Name

Legacy Networking API Usage

### Detection

```text
HttpWebRequest
HttpWebResponse
WebRequest
WebResponse
WebClient
```

### Impact

Application uses legacy HTTP networking APIs that increase migration complexity and prevent adoption of modern dependency injection, resiliency policies, centralized configuration, and efficient connection management.

### Remediation Effort

| Occurrences | Effort |
|-------------|--------|
| < 10 | Small |
| 10 - 50 | Medium |
| > 50 | Large |

Increase effort classification when:

- Custom wrapper classes exist
- Shared networking frameworks are used
- Custom authentication handlers are implemented
- Extensive `ServicePointManager` configuration exists

### Recommendation

Refactor network communications to use `HttpClient` and `IHttpClientFactory`, convert synchronous operations to asynchronous patterns, and review authentication, timeout, proxy, certificate, and connection management requirements during migration.

### Suggested Severity

| Condition | Severity |
|------------|------------|
| HttpWebRequest usage only | Medium |
| HttpWebRequest with ServicePointManager usage | High |
| Certificate validation bypass detected | High |
| Migration target is .NET 6+ | High |