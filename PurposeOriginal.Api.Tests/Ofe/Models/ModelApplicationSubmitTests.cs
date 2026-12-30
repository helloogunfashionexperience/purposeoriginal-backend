using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Data;
using PurposeOriginal.Api.Domain.Files;
using PurposeOriginal.Api.Domain.Mailing;
using PurposeOriginal.Api.Tests.Infrastructure;

namespace PurposeOriginal.Api.Tests.Ofe.Models;

[Collection(ApiCollection.Name)]
public class ModelApplicationSubmitTests(ApiFactory api) : IAsyncLifetime
{
    private HttpClient _browser = null!;
    private TestEdition _edition = null!;

    public async ValueTask InitializeAsync()
    {
        api.Clock.Reset();
        _browser = api.CreateBrowser();
        _edition = await api.CreateEditionAsync(minAge: 16, maxAge: 30);
    }

    public ValueTask DisposeAsync()
    {
        api.Clock.Reset();
        return ValueTask.CompletedTask;
    }

    private Task<HttpResponseMessage> SubmitAsync(Dictionary<string, object?> form, string? slug = null) =>
        _browser.PostAsJsonAsync($"/api/ofe/{slug ?? _edition.Slug}/model-applications", form);

    private async Task<T> Query<T>(Func<AppDbContext, Task<T>> query)
    {
        T result = default!;
        await api.WithDbAsync(async db => result = await query(db));
        return result;
    }

    private Task<FileStatus[]> StatusesAsync(ModelTestData.Portfolio p) =>
        Query(db => db.StoredFiles.Where(f => new[] { p.Polaroid, p.Headshot, p.FullBody, p.WalkVideo }.Contains(f.Id))
            .Select(f => f.Status).ToArrayAsync());

    private static string Email(Dictionary<string, object?> form) => (string)form.Section("aboutYou")["email"]!;

    [Fact]
    public async Task A_complete_application_is_saved_with_its_files_attached_and_one_email_queued()
    {
        var files = await _browser.UploadPortfolioAsync(_edition.Slug);
        var form = ModelTestData.Application(files);

        var response = await SubmitAsync(form);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var json = await response.ReadJsonAsync();
        Assert.Equal("Submitted", json.GetProperty("status").GetString());
        var id = json.GetProperty("applicationId").GetGuid();

        var saved = await Query(db => db.ModelApplications.AsNoTracking().SingleAsync(a => a.Id == id));
        Assert.Equal(_edition.CastingId, saved.CastingId);
        Assert.Equal("+2348031234567", saved.PhoneNumber);
        Assert.Equal(175m, saved.HeightCm);
        Assert.Equal("8", saved.DressSize);
        Assert.Equal(TestClock.Default.UtcDateTime, saved.DataStorageConsentAt);
        Assert.All(await StatusesAsync(files), s => Assert.Equal(FileStatus.Attached, s));

        var emails = await Query(db => db.OutboundEmails.AsNoTracking().Where(e => e.ToEmail == Email(form)).ToListAsync());
        var email = Assert.Single(emails);
        Assert.Equal(EmailTemplate.ModelApplicationReceived, email.Template);
        Assert.Contains("Ada", email.TextBody);
    }

    [Fact]
    public async Task Imperial_measurements_are_stored_in_cm_and_kg()
    {
        var form = ModelTestData.Application(await _browser.UploadPortfolioAsync(_edition.Slug));
        var m = form.Section("measurements");
        m["unit"] = "imperial";
        m["height"] = 69;          // inches
        m["weight"] = 130;         // pounds
        m["chestBust"] = 33; m["waist"] = 25; m["hips"] = 36; m["shoulderWidth"] = 15;

        var response = await SubmitAsync(form);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var saved = await Query(db => db.ModelApplications.AsNoTracking().SingleAsync(a => a.Email == Email(form)));
        Assert.Equal(175.3m, saved.HeightCm);
        Assert.Equal(59.0m, saved.WeightKg);
        Assert.Equal(38.1m, saved.ShoulderWidthCm);
        Assert.Equal("imperial", saved.SubmittedUnits);
    }

    [Fact]
    public async Task Female_only_answers_are_dropped_for_men_and_experience_details_without_experience()
    {
        var form = ModelTestData.Application(await _browser.UploadPortfolioAsync(_edition.Slug));
        form.Section("aboutYou")["gender"] = "Male";
        form.Section("experience")["hasRunwayExperience"] = false;

        Assert.Equal(HttpStatusCode.Created, (await SubmitAsync(form)).StatusCode);

        var saved = await Query(db => db.ModelApplications.AsNoTracking().SingleAsync(a => a.Email == Email(form)));
        Assert.Null(saved.DressSize);
        Assert.Null(saved.ComfortableInHeels);
        Assert.Null(saved.YearsOfExperience);
        Assert.Null(saved.BrandsWorkedWith);
    }

    [Theory]
    [InlineData(15, "This casting is for ages 16 to 30.")]
    [InlineData(31, "This casting is for ages 16 to 30.")]
    public async Task An_age_outside_the_casting_range_is_refused(int age, string message)
    {
        var form = ModelTestData.Application(await _browser.UploadPortfolioAsync(_edition.Slug));
        form.Section("aboutYou")["age"] = age;

        var response = await SubmitAsync(form);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(message, await response.FieldErrorsAsync("aboutYou.age"));
    }

    [Fact]
    public async Task Every_consent_is_required()
    {
        var form = ModelTestData.Application(await _browser.UploadPortfolioAsync(_edition.Slug));
        form.Section("consent")["agreeToRules"] = false;
        form.Section("consent")["consentToDataStorage"] = false;

        var response = await SubmitAsync(form);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotEmpty(await response.FieldErrorsAsync("consent.agreeToRules"));
        Assert.NotEmpty(await response.FieldErrorsAsync("consent.consentToDataStorage"));
        Assert.Empty(await response.FieldErrorsAsync("consent.infoAccurate"));
    }

    [Fact]
    public async Task Runway_experience_needs_years_and_brands()
    {
        var form = ModelTestData.Application(await _browser.UploadPortfolioAsync(_edition.Slug));
        form.Section("experience")["yearsOfExperience"] = null;
        form.Section("experience")["brandsWorkedWith"] = "  ";

        var response = await SubmitAsync(form);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotEmpty(await response.FieldErrorsAsync("experience.yearsOfExperience"));
        Assert.NotEmpty(await response.FieldErrorsAsync("experience.brandsWorkedWith"));
    }

    [Fact]
    public async Task Measurements_in_the_wrong_unit_are_caught()
    {
        var form = ModelTestData.Application(await _browser.UploadPortfolioAsync(_edition.Slug));
        form.Section("measurements")["height"] = 69;   // inches, but the unit says metric

        var response = await SubmitAsync(form);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotEmpty(await response.FieldErrorsAsync("measurements.height"));
    }

    [Fact]
    public async Task A_failed_submit_saves_nothing_and_the_same_files_work_on_the_next_try()
    {
        var files = await _browser.UploadPortfolioAsync(_edition.Slug);
        var form = ModelTestData.Application(files);
        form.Section("aboutYou")["age"] = 12;
        form["keepMeUpdated"] = true;

        Assert.Equal(HttpStatusCode.BadRequest, (await SubmitAsync(form)).StatusCode);
        Assert.False(await Query(db => db.ModelApplications.AnyAsync(a => a.Email == Email(form))));
        Assert.False(await Query(db => db.OutboundEmails.AnyAsync(e => e.ToEmail == Email(form))));
        Assert.False(await Query(db => db.Subscribers.AnyAsync(s => s.Email == Email(form))));
        Assert.All(await StatusesAsync(files), s => Assert.Equal(FileStatus.Pending, s));

        form.Section("aboutYou")["age"] = 18;
        Assert.Equal(HttpStatusCode.Created, (await SubmitAsync(form)).StatusCode);
        Assert.All(await StatusesAsync(files), s => Assert.Equal(FileStatus.Attached, s));
    }

    [Fact]
    public async Task A_file_from_another_edition_is_refused()
    {
        var other = await api.CreateEditionAsync();
        var files = await _browser.UploadPortfolioAsync(_edition.Slug) with
        {
            Headshot = await _browser.UploadOkAsync(other.Slug, "Headshot"),
        };

        var response = await SubmitAsync(ModelTestData.Application(files));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotEmpty(await response.FieldErrorsAsync("portfolio.headshotFileId"));
    }

    [Fact]
    public async Task A_file_uploaded_as_another_kind_is_refused()
    {
        var p = await _browser.UploadPortfolioAsync(_edition.Slug);
        var swapped = p with { Polaroid = p.Headshot, Headshot = p.Polaroid };

        var response = await SubmitAsync(ModelTestData.Application(swapped));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("This file was uploaded as Headshot, not Polaroid.", await response.FieldErrorsAsync("portfolio.polaroidFileId"));
    }

    [Fact]
    public async Task A_file_already_in_another_application_is_refused()
    {
        var first = await _browser.UploadPortfolioAsync(_edition.Slug);
        Assert.Equal(HttpStatusCode.Created, (await SubmitAsync(ModelTestData.Application(first))).StatusCode);
        var second = await _browser.UploadPortfolioAsync(_edition.Slug) with { WalkVideo = first.WalkVideo };

        var response = await SubmitAsync(ModelTestData.Application(second));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotEmpty(await response.FieldErrorsAsync("portfolio.walkVideoFileId"));
    }

    [Fact]
    public async Task An_upload_older_than_23_hours_must_be_uploaded_again()
    {
        var files = await _browser.UploadPortfolioAsync(_edition.Slug);
        api.Clock.Set(TestClock.Default.AddHours(23).AddMinutes(1));

        var response = await SubmitAsync(ModelTestData.Application(files));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("This upload has expired. Upload it again.", await response.FieldErrorsAsync("portfolio.polaroidFileId"));
    }

    [Fact]
    public async Task Sending_the_same_application_again_returns_the_original()
    {
        var form = ModelTestData.Application(await _browser.UploadPortfolioAsync(_edition.Slug));
        var first = await (await SubmitAsync(form)).ReadJsonAsync();

        var again = await SubmitAsync(form);

        Assert.Equal(HttpStatusCode.Created, again.StatusCode);
        Assert.Equal(first.GetProperty("applicationId").GetGuid(), (await again.ReadJsonAsync()).GetProperty("applicationId").GetGuid());
        Assert.Equal(1, await Query(db => db.OutboundEmails.CountAsync(e => e.ToEmail == Email(form))));
    }

    [Fact]
    public async Task A_second_application_with_the_same_email_in_any_case_is_a_conflict()
    {
        var form = ModelTestData.Application(await _browser.UploadPortfolioAsync(_edition.Slug));
        Assert.Equal(HttpStatusCode.Created, (await SubmitAsync(form)).StatusCode);
        var second = ModelTestData.Application(await _browser.UploadPortfolioAsync(_edition.Slug), Email(form).ToUpperInvariant());

        var response = await SubmitAsync(second);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Ticking_keep_me_updated_adds_the_applicant_to_the_mailing_list_and_unticked_does_not()
    {
        var ticked = ModelTestData.Application(await _browser.UploadPortfolioAsync(_edition.Slug));
        ticked["keepMeUpdated"] = true;
        var unticked = ModelTestData.Application(await _browser.UploadPortfolioAsync(_edition.Slug));

        Assert.Equal(HttpStatusCode.Created, (await SubmitAsync(ticked)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await SubmitAsync(unticked)).StatusCode);

        var subscriber = await Query(db => db.Subscribers.AsNoTracking().SingleAsync(s => s.Email == Email(ticked)));
        Assert.Equal(SubscriberSource.Model, subscriber.Source);
        Assert.Equal(_edition.Id, subscriber.SourceEventId);
        Assert.False(await Query(db => db.Subscribers.AnyAsync(s => s.Email == Email(unticked))));
    }

    [Fact]
    public async Task Submitting_after_the_model_call_closes_is_refused()
    {
        var files = await _browser.UploadPortfolioAsync(_edition.Slug);
        await api.WithDbAsync(db => db.Events.Where(e => e.Id == _edition.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.CastingClosesAt, TestClock.Default.UtcDateTime.AddMinutes(-1))));

        var response = await SubmitAsync(ModelTestData.Application(files));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.All(await StatusesAsync(files), s => Assert.Equal(FileStatus.Pending, s));
    }
}
