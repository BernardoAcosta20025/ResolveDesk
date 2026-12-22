using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ResolveDesk.Domain.Exceptions;

namespace ResolveDesk.WebAPI.Middleware;

public sealed class GlobalExceptionHandler : IExceptionHandler
{
    private readonly IProblemDetailsService _problemDetailsService;
    private readonly ILogger<GlobalExceptionHandler> _logger;
    private readonly IHostEnvironment _environment;

    public GlobalExceptionHandler(
        IProblemDetailsService problemDetailsService,
        ILogger<GlobalExceptionHandler> logger,
        IHostEnvironment environment)
    {
        _problemDetailsService = problemDetailsService ?? throw new ArgumentNullException(nameof(problemDetailsService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var (statusCode, title, type, detail) = MapException(exception);

        if (statusCode >= StatusCodes.Status500InternalServerError)
        {
            _logger.LogError(exception, "Unhandled exception while processing {Method} {Path}",
                httpContext.Request.Method, httpContext.Request.Path);
        }
        else
        {
            _logger.LogWarning(exception, "Handled domain exception ({StatusCode}) while processing {Method} {Path}",
                statusCode, httpContext.Request.Method, httpContext.Request.Path);
        }

        httpContext.Response.StatusCode = statusCode;

        var problemDetails = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Type = type,
            Detail = detail,
            Instance = httpContext.Request.Path
        };
        problemDetails.Extensions["traceId"] = httpContext.TraceIdentifier;

        var context = new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = problemDetails
        };

        if (!await _problemDetailsService.TryWriteAsync(context))
        {
            await httpContext.Response.WriteAsJsonAsync(problemDetails, cancellationToken);
        }

        return true;
    }

    private (int StatusCode, string Title, string Type, string Detail) MapException(Exception exception)
    {
        return exception switch
        {
            NotFoundException => (
                StatusCodes.Status404NotFound,
                "Recurso no encontrado",
                "https://tools.ietf.org/html/rfc9110#section-15.5.5",
                exception.Message),

            ForbiddenException => (
                StatusCodes.Status403Forbidden,
                "Acceso denegado",
                "https://tools.ietf.org/html/rfc9110#section-15.5.4",
                exception.Message),

            ConflictException => (
                StatusCodes.Status409Conflict,
                "Conflicto de recurso",
                "https://tools.ietf.org/html/rfc9110#section-15.5.10",
                exception.Message),

            UnauthorizedException => (
                StatusCodes.Status401Unauthorized,
                "No autorizado",
                "https://tools.ietf.org/html/rfc9110#section-15.5.2",
                exception.Message),

            PayloadTooLargeException => (
                StatusCodes.Status413PayloadTooLarge,
                "Archivo demasiado grande",
                "https://tools.ietf.org/html/rfc9110#section-15.5.14",
                exception.Message),

            BusinessRuleException or DomainException => (
                StatusCodes.Status400BadRequest,
                "Solicitud inválida",
                "https://tools.ietf.org/html/rfc9110#section-15.5.1",
                exception.Message),

            BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge } => (
                StatusCodes.Status413PayloadTooLarge,
                "Archivo demasiado grande",
                "https://tools.ietf.org/html/rfc9110#section-15.5.14",
                "El archivo enviado excede el tamaño máximo permitido de 5 MB."),

            BadHttpRequestException badHttpRequestException => (
                StatusCodes.Status400BadRequest,
                "Solicitud inválida",
                "https://tools.ietf.org/html/rfc9110#section-15.5.1",
                badHttpRequestException.Message),

            InvalidDataException invalidDataException
                when invalidDataException.Message.Contains("Multipart body length limit", StringComparison.OrdinalIgnoreCase) => (
                StatusCodes.Status413PayloadTooLarge,
                "Archivo demasiado grande",
                "https://tools.ietf.org/html/rfc9110#section-15.5.14",
                "El archivo enviado excede el tamaño máximo permitido de 5 MB."),

            InvalidDataException invalidDataException => (
                StatusCodes.Status400BadRequest,
                "Solicitud inválida",
                "https://tools.ietf.org/html/rfc9110#section-15.5.1",
                invalidDataException.Message),

            DbUpdateConcurrencyException => (
                StatusCodes.Status409Conflict,
                "Conflicto de concurrencia",
                "https://tools.ietf.org/html/rfc9110#section-15.5.10",
                "El registro fue modificado por otro usuario. Recarga los datos e intenta nuevamente."),

            DbUpdateException { InnerException: PostgresException { SqlState: "23505" } } => (
                StatusCodes.Status409Conflict,
                "Conflicto de recurso",
                "https://tools.ietf.org/html/rfc9110#section-15.5.10",
                "Ya existe un recurso con el mismo valor único."),

            DbUpdateException { InnerException: PostgresException { SqlState: "23514" } } => (
                StatusCodes.Status400BadRequest,
                "Solicitud inválida",
                "https://tools.ietf.org/html/rfc9110#section-15.5.1",
                "Los datos enviados incumplen una restricción de integridad de datos."),

            _ => (
                StatusCodes.Status500InternalServerError,
                "Error interno del servidor",
                "https://tools.ietf.org/html/rfc9110#section-15.6.1",
                _environment.IsDevelopment()
                    ? exception.Message
                    : "Ocurrió un error inesperado al procesar la solicitud.")
        };
    }
}
