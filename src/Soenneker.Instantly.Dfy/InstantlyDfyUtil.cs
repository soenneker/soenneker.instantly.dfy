using Microsoft.Extensions.Configuration;
using Microsoft.Kiota.Abstractions;
using Microsoft.Extensions.Logging;
using Soenneker.Extensions.Task;
using Soenneker.Extensions.ValueTask;
using Soenneker.Instantly.ClientUtil.Abstract;
using Soenneker.Instantly.Dfy.Abstract;
using Soenneker.Instantly.OpenApiClient;
using Soenneker.Instantly.OpenApiClient.Api.V2.DfyEmailAccountOrders.Accounts;
using Soenneker.Instantly.OpenApiClient.Api.V2.DfyEmailAccountOrders;
using Soenneker.Instantly.OpenApiClient.Models;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Soenneker.Instantly.Dfy;

/// <inheritdoc cref="IInstantlyDfyUtil" />
public sealed class InstantlyDfyUtil : IInstantlyDfyUtil
{
    private static readonly Action<ILogger, bool?, Exception?> _logCreate =
        LoggerMessage.Define<bool?>(LogLevel.Debug, default, "Creating Instantly DFY email account order. Simulation: {simulation}", new LogDefineOptions { SkipEnabledCheck = true });

    private static readonly Action<ILogger, int?, Exception?> _logCancel =
        LoggerMessage.Define<int?>(LogLevel.Warning, default, "Cancelling Instantly DFY email accounts. Count: {count}");

    private static readonly Action<ILogger, int?, Exception?> _logCheckDomains =
        LoggerMessage.Define<int?>(LogLevel.Debug, default, "Checking Instantly DFY domain availability. Count: {count}", new LogDefineOptions { SkipEnabledCheck = true });

    private static readonly Action<ILogger, string?, Exception?> _logSimilarDomains =
        LoggerMessage.Define<string?>(LogLevel.Debug, default, "Generating Instantly DFY similar domains for {domain}...", new LogDefineOptions { SkipEnabledCheck = true });

    private const int _batchSize = 100;

    private readonly IInstantlyOpenApiClientUtil _instantlyOpenApiClientUtil;
    private readonly ILogger<InstantlyDfyUtil> _logger;
    private readonly bool _log;

    public InstantlyDfyUtil(IInstantlyOpenApiClientUtil instantlyOpenApiClientUtil, ILogger<InstantlyDfyUtil> logger,
        IConfiguration config)
    {
        _instantlyOpenApiClientUtil = instantlyOpenApiClientUtil;
        _logger = logger;
        _log = config.GetValue<bool>("Instantly:LogEnabled");
    }

    public async ValueTask<CreateDfyEmailAccountOrder200Response?> Create(CreateDfyEmailAccountOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        if (_log && _logger.IsEnabled(LogLevel.Debug))
            _logCreate(_logger, request.Simulation, null);

        InstantlyOpenApiClient client = await _instantlyOpenApiClientUtil.Get(cancellationToken).NoSync();

        return await client.Api.V2.DfyEmailAccountOrders.PostAsync(request, cancellationToken: cancellationToken)
                           .NoSync();
    }

    public ValueTask<CreateDfyEmailAccountOrder200Response?> Create(
        List<CreateDfyEmailAccountOrderRequestItemsItem> items,
        CreateDfyEmailAccountOrderRequestOrderType orderType = CreateDfyEmailAccountOrderRequestOrderType.Dfy,
        bool simulation = false, CancellationToken cancellationToken = default)
    {
        var request = new CreateDfyEmailAccountOrderRequest
        {
            Items = items,
            OrderType = orderType,
            Simulation = simulation
        };

        return Create(request, cancellationToken);
    }

    public ValueTask<CreateDfyEmailAccountOrder200Response?> Simulate(CreateDfyEmailAccountOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        request.Simulation = true;

        return Create(request, cancellationToken);
    }

    public async ValueTask<ListDfyEmailAccountOrder200Response?> GetList(int? limit = null,
        string? startingAfter = null, CancellationToken cancellationToken = default)
    {
        if (_log)
            _logger.LogDebug("Getting Instantly DFY email account orders...");

        InstantlyOpenApiClient client = await _instantlyOpenApiClientUtil.Get(cancellationToken).NoSync();

        var endpoint = client.Api.V2.DfyEmailAccountOrders;
        if (limit is null && startingAfter is null)
            return await endpoint.GetAsync(cancellationToken: cancellationToken).NoSync();

        return await endpoint.GetAsync(ConfigureOrders(limit, startingAfter), cancellationToken).NoSync();
    }

    private static Action<RequestConfiguration<DfyEmailAccountOrdersRequestBuilder.DfyEmailAccountOrdersRequestBuilderGetQueryParameters>>
        ConfigureOrders(int? limit, string? startingAfter) => config =>
    {
        config.QueryParameters.Limit = limit;
        config.QueryParameters.StartingAfter = startingAfter;
    };

    public async ValueTask<ListDfyEmailAccountOrder200Response> GetAll(string? startingAfter = null,
        CancellationToken cancellationToken = default)
    {
        var result = new ListDfyEmailAccountOrder200Response();
        InstantlyOpenApiClient client = await _instantlyOpenApiClientUtil.Get(cancellationToken).NoSync();
        var endpoint = client.Api.V2.DfyEmailAccountOrders;
        Action<RequestConfiguration<DfyEmailAccountOrdersRequestBuilder.DfyEmailAccountOrdersRequestBuilderGetQueryParameters>> configurePage = config =>
        {
            config.QueryParameters.Limit = _batchSize;
            config.QueryParameters.StartingAfter = startingAfter;
        };

        while (true)
        {
            if (_log)
                _logger.LogDebug("Getting Instantly DFY email account orders...");

            ListDfyEmailAccountOrder200Response? response = await endpoint.GetAsync(configurePage, cancellationToken).NoSync();

            if (response?.Items == null || response.Items.Count == 0)
                break;

            if (result.Items == null) result.Items = response.Items;
            else result.Items.AddRange(response.Items);
            result.NextStartingAfter = response.NextStartingAfter;

            if (response.Items.Count < _batchSize || string.IsNullOrWhiteSpace(response.NextStartingAfter))
                break;

            if (response.NextStartingAfter == startingAfter)
                throw new InvalidOperationException("Instantly returned a repeated DFY order pagination cursor.");

            startingAfter = response.NextStartingAfter;
        }

        result.Items ??= [];
        return result;
    }

    public async ValueTask<ListDfyEmailAccountOrdersAccounts200Response?> GetAccountList(int? limit = null,
        string? startingAfter = null, bool? withPasswords = null, CancellationToken cancellationToken = default)
    {
        if (_log)
            _logger.LogDebug("Getting Instantly DFY email accounts...");

        InstantlyOpenApiClient client = await _instantlyOpenApiClientUtil.Get(cancellationToken).NoSync();

        var endpoint = client.Api.V2.DfyEmailAccountOrders.Accounts;
        if (limit is null && startingAfter is null && withPasswords is null)
            return await endpoint.GetAsync(cancellationToken: cancellationToken).NoSync();

        return await endpoint.GetAsync(ConfigureAccounts(limit, startingAfter, withPasswords), cancellationToken).NoSync();
    }

    private static Action<RequestConfiguration<AccountsRequestBuilder.AccountsRequestBuilderGetQueryParameters>>
        ConfigureAccounts(int? limit, string? startingAfter, bool? withPasswords) => config =>
    {
        config.QueryParameters.Limit = limit;
        config.QueryParameters.StartingAfter = startingAfter;
        config.QueryParameters.WithPasswords = withPasswords;
    };

    public async ValueTask<ListDfyEmailAccountOrdersAccounts200Response> GetAllAccounts(string? startingAfter = null,
        bool? withPasswords = null, CancellationToken cancellationToken = default)
    {
        var result = new ListDfyEmailAccountOrdersAccounts200Response();
        InstantlyOpenApiClient client = await _instantlyOpenApiClientUtil.Get(cancellationToken).NoSync();
        var endpoint = client.Api.V2.DfyEmailAccountOrders.Accounts;
        Action<RequestConfiguration<AccountsRequestBuilder.AccountsRequestBuilderGetQueryParameters>> configurePage = config =>
        {
            config.QueryParameters.Limit = _batchSize;
            config.QueryParameters.StartingAfter = startingAfter;
            config.QueryParameters.WithPasswords = withPasswords;
        };

        while (true)
        {
            if (_log)
                _logger.LogDebug("Getting Instantly DFY email accounts...");

            ListDfyEmailAccountOrdersAccounts200Response? response = await endpoint.GetAsync(configurePage, cancellationToken).NoSync();

            if (response?.Items == null || response.Items.Count == 0)
                break;

            if (result.Items == null) result.Items = response.Items;
            else result.Items.AddRange(response.Items);
            result.NextStartingAfter = response.NextStartingAfter;

            if (response.Items.Count < _batchSize || string.IsNullOrWhiteSpace(response.NextStartingAfter))
                break;

            if (response.NextStartingAfter == startingAfter)
                throw new InvalidOperationException("Instantly returned a repeated DFY account pagination cursor.");

            startingAfter = response.NextStartingAfter;
        }

        result.Items ??= [];
        return result;
    }

    public async ValueTask<CancelDfyEmailAccounts200Response?> CancelAccounts(CancelDfyEmailAccountsRequest request,
        CancellationToken cancellationToken = default)
    {
        if (_log)
            _logCancel(_logger, request.Accounts?.Count, null);

        InstantlyOpenApiClient client = await _instantlyOpenApiClientUtil.Get(cancellationToken).NoSync();

        return await client.Api.V2.DfyEmailAccountOrders.Accounts.Cancel
                           .PostAsync(request, cancellationToken: cancellationToken).NoSync();
    }

    public ValueTask<CancelDfyEmailAccounts200Response?> CancelAccounts(List<string> accounts,
        CancellationToken cancellationToken = default)
    {
        var request = new CancelDfyEmailAccountsRequest
        {
            Accounts = accounts
        };

        return CancelAccounts(request, cancellationToken);
    }

    public async ValueTask<CheckDomainsAvailability200Response?> CheckDomainsAvailability(
        CheckDomainsAvailabilityRequest request, CancellationToken cancellationToken = default)
    {
        if (_log && _logger.IsEnabled(LogLevel.Debug))
            _logCheckDomains(_logger, request.Domains?.Count, null);

        InstantlyOpenApiClient client = await _instantlyOpenApiClientUtil.Get(cancellationToken).NoSync();

        return await client.Api.V2.DfyEmailAccountOrders.Domains.Check
                           .PostAsync(request, cancellationToken: cancellationToken).NoSync();
    }

    public ValueTask<CheckDomainsAvailability200Response?> CheckDomainsAvailability(List<string> domains,
        CancellationToken cancellationToken = default)
    {
        var request = new CheckDomainsAvailabilityRequest
        {
            Domains = domains
        };

        return CheckDomainsAvailability(request, cancellationToken);
    }

    public async ValueTask<CheckDomainsAvailability200ResponseResultsItem?> CheckDomainAvailability(string domain,
        CancellationToken cancellationToken = default)
    {
        CheckDomainsAvailability200Response? response =
            await CheckDomainsAvailability([domain], cancellationToken).NoSync();

        return response?.Results is { Count: > 0 } results ? results[0] : null;
    }

    public async ValueTask<GenerateSimilarDomains200Response?> GenerateSimilarDomains(
        GenerateSimilarDomainsRequest request, CancellationToken cancellationToken = default)
    {
        if (_log && _logger.IsEnabled(LogLevel.Debug))
            _logSimilarDomains(_logger, request.Domain, null);

        InstantlyOpenApiClient client = await _instantlyOpenApiClientUtil.Get(cancellationToken).NoSync();

        return await client.Api.V2.DfyEmailAccountOrders.Domains.Similar
                           .PostAsync(request, cancellationToken: cancellationToken).NoSync();
    }

    public ValueTask<GenerateSimilarDomains200Response?> GenerateSimilarDomains(string domain,
        List<GenerateSimilarDomainsRequestTldsItem?>? tlds = null, CancellationToken cancellationToken = default)
    {
        var request = new GenerateSimilarDomainsRequest
        {
            Domain = domain,
            Tlds = tlds
        };

        return GenerateSimilarDomains(request, cancellationToken);
    }

    public async ValueTask<PreWarmedUpDomainsList200Response?> GetPreWarmedUpDomains(
        PreWarmedUpDomainsListRequest request, CancellationToken cancellationToken = default)
    {
        if (_log)
            _logger.LogDebug("Getting Instantly DFY pre-warmed up domains...");

        InstantlyOpenApiClient client = await _instantlyOpenApiClientUtil.Get(cancellationToken).NoSync();

        return await client.Api.V2.DfyEmailAccountOrders.Domains.PreWarmedUpList
                           .PostAsync(request, cancellationToken: cancellationToken).NoSync();
    }

    public ValueTask<PreWarmedUpDomainsList200Response?> GetPreWarmedUpDomains(
        CancellationToken cancellationToken = default)
    {
        return GetPreWarmedUpDomains(new PreWarmedUpDomainsListRequest(), cancellationToken);
    }
}
