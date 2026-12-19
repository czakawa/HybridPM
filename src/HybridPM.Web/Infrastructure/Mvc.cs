using System.Globalization;
using HybridPM.Core;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;

namespace HybridPM.Web.Infrastructure;

public static class RequestExtensions
{
    /// <summary>Żądanie wysłane z JavaScriptu oczekuje JSON, a nie strony.</summary>
    public static bool IsFetch(this HttpRequest request) => request.Headers.XRequestedWith == "fetch";
}

/// <summary>Zamienia naruszone reguły na zrozumiały komunikat: JSON dla skryptów, powiadomienie dla stron.</summary>
public class DomainErrorFilter(ITempDataDictionaryFactory tempData, ILogger<DomainErrorFilter> logger) : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        int? status = context.Exception switch
        {
            DomainException => StatusCodes.Status422UnprocessableEntity,
            ConflictException or DbUpdateException => StatusCodes.Status409Conflict,
            NotFoundException => StatusCodes.Status404NotFound,
            ForbiddenException => StatusCodes.Status403Forbidden,
            _ => null
        };
        if (status is null) return;
        // Np. dwie osoby jednocześnie dodały to samo i baza odrzuciła drugi zapis.
        if (context.Exception is DbUpdateException and not DbUpdateConcurrencyException) logger.LogWarning(context.Exception, "Baza odrzuciła zapis.");
        var message = context.Exception is DbUpdateException ? new ConflictException().Message : context.Exception.Message;
        var request = context.HttpContext.Request;
        if (request.IsFetch()) context.Result = new JsonResult(new { error = message }) { StatusCode = status };
        else if (status == StatusCodes.Status404NotFound) context.Result = new NotFoundResult();
        else
        {
            tempData.GetTempData(context.HttpContext)["Error"] = message;
            var back = Uri.TryCreate(request.Headers.Referer, UriKind.Absolute, out var referer) && referer.Authority == request.Host.Value
                && HttpMethods.IsPost(request.Method) ? referer.PathAndQuery : "/";
            context.Result = new LocalRedirectResult(back);
        }
        context.ExceptionHandled = true;
    }
}

/// <summary>Przyjmuje liczby z kropką i z przecinkiem, niezależnie od ustawień przeglądarki.</summary>
public class NumberBinderProvider : IModelBinderProvider
{
    public IModelBinder? GetBinder(ModelBinderProviderContext context) =>
        context.Metadata.UnderlyingOrModelType == typeof(double) || context.Metadata.UnderlyingOrModelType == typeof(decimal) ? new NumberBinder() : null;

    private sealed class NumberBinder : IModelBinder
    {
        public Task BindModelAsync(ModelBindingContext context)
        {
            var value = context.ValueProvider.GetValue(context.ModelName);
            if (value == ValueProviderResult.None) return Task.CompletedTask;
            context.ModelState.SetModelValue(context.ModelName, value);
            var text = value.FirstValue?.Replace(" ", "").Replace("\u00a0", "").Replace(',', '.');
            if (string.IsNullOrEmpty(text))
            {
                if (context.ModelMetadata.IsReferenceOrNullableType) context.Result = ModelBindingResult.Success(null);
                else context.ModelState.TryAddModelError(context.ModelName, "Podaj liczbę.");
            }
            else if (decimal.TryParse(text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number))
                context.Result = ModelBindingResult.Success(context.ModelMetadata.UnderlyingOrModelType == typeof(double) ? (double)number : number);
            else context.ModelState.TryAddModelError(context.ModelName, "To nie jest liczba.");
            return Task.CompletedTask;
        }
    }
}

public static class PolishBinding
{
    public static void Apply(DefaultModelBindingMessageProvider p)
    {
        p.SetValueMustNotBeNullAccessor(_ => "To pole jest wymagane.");
        p.SetValueIsInvalidAccessor(v => $"Wartość „{v}” jest nieprawidłowa.");
        p.SetAttemptedValueIsInvalidAccessor((v, _) => $"Wartość „{v}” jest nieprawidłowa.");
        p.SetValueMustBeANumberAccessor(_ => "Podaj liczbę.");
        p.SetMissingBindRequiredValueAccessor(_ => "To pole jest wymagane.");
    }
}

/// <summary>Wspólne zachowanie kontrolerów: ten sam wynik akcji dla formularza i dla skryptu.</summary>
public abstract class AppController : Controller
{
    protected IActionResult Done(string? message, string action, object? route = null, string? controller = null)
    {
        if (Request.IsFetch()) return Json(new { message });
        if (message is not null) TempData["Message"] = message;
        return controller is null ? RedirectToAction(action, route) : RedirectToAction(action, controller, route);
    }

    protected string FirstError() => ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).FirstOrDefault(e => e.Length > 0) ?? "Formularz zawiera błędy.";

    /// <summary>Błędne dane z formularza bez własnej strony zgłaszamy jak naruszoną regułę.</summary>
    protected void EnsureValid()
    {
        if (!ModelState.IsValid) throw new DomainException(FirstError());
    }
}
