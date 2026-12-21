using AutoMapper;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Application.Services.Caching;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Common.Models.Base;
using OZE.Domain.Entities;

namespace OZE.Application.Services
{
    public class ClinicServiceService : IClinicServiceService
    {
        private const string ActiveServicesCacheKey = "ClinicServices_ActiveList";

        private readonly IServiceRepository _serviceRepository;
        private readonly IMapper _mapper;
        private readonly ILogger<ClinicServiceService> _logger;
        private readonly IDistributedCache? _cache;
        private readonly IAuditLogService? _auditLog;
        private readonly INotificationService? _notifications;

        public ClinicServiceService(
            IServiceRepository serviceRepository,
            IMapper mapper,
            ILogger<ClinicServiceService> logger,
            IDistributedCache? cache = null,
            IAuditLogService? auditLog = null,
            INotificationService? notifications = null)
        {
            _serviceRepository = serviceRepository;
            _mapper = mapper;
            _logger = logger;
            _cache = cache;
            _auditLog = auditLog;
            _notifications = notifications;
        }

        public async Task<ApiResponse<PagedResult<ServiceDto>>> GetServicesAsync(
            ServiceQueryParameters parameters,
            CancellationToken cancellationToken = default)
        {
            var pagedServices = await _serviceRepository.GetAllAsync(parameters, cancellationToken);
            var response = pagedServices.ToPagedApiResponse<Service, ServiceDto>(_mapper);
            if (parameters.IncludeVariants && response.Data != null)
            {
                // One query for the page and its variants instead of one variants call per service
                var variantsById = pagedServices.Items.ToDictionary(s => s.Id, s => s.Variants);
                foreach (var dto in response.Data.Items)
                {
                    var variants = variantsById.TryGetValue(dto.Id, out var list) ? list : new List<ServiceVariant>();
                    dto.Variants = _mapper.Map<List<ServiceVariantDto>>(variants.OrderBy(v => v.DisplayOrder).ThenBy(v => v.Id).ToList());
                }
            }

            return response;
        }

        public async Task<ApiResponse<string>> GetNextServiceCodeAsync(CancellationToken cancellationToken = default)
        {
            var highest = 0;
            foreach (var code in await _serviceRepository.GetServiceCodesAsync(cancellationToken))
            {
                var match = System.Text.RegularExpressions.Regex.Match(code ?? string.Empty, @"^DV(\d+)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (match.Success && int.TryParse(match.Groups[1].Value, out var number) && number > highest)
                {
                    highest = number;
                }
            }

            return ApiResponse<string>.SuccessResult($"DV{highest + 1:D3}");
        }

        public async Task<ApiResponse<IReadOnlyList<ServiceDto>>> GetActiveServicesAsync(
            CancellationToken cancellationToken = default)
        {
            var cachedDtos = _cache == null ? null : await _cache.GetJsonAsync<List<ServiceDto>>(ActiveServicesCacheKey, cancellationToken);
            if (cachedDtos != null)
            {
                return ApiResponse<IReadOnlyList<ServiceDto>>.SuccessResult(cachedDtos.AsReadOnly());
            }

            var services = await _serviceRepository.GetActiveServicesAsync(cancellationToken);
            var dtos = _mapper.Map<List<ServiceDto>>(services);

            if (_cache != null)
            {
                await _cache.SetJsonAsync(ActiveServicesCacheKey, dtos, new DistributedCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10),
                    SlidingExpiration = TimeSpan.FromMinutes(2)
                }, cancellationToken);
            }

            return ApiResponse<IReadOnlyList<ServiceDto>>.SuccessResult(dtos.AsReadOnly());
        }

        public async Task<ApiResponse<ServiceDto>> GetServiceByIdAsync(
            int id,
            CancellationToken cancellationToken = default)
        {
            var service = await _serviceRepository.GetByIdAsync(id, asNoTracking: true, cancellationToken);
            if (service == null)
            {
                return ApiResponse<ServiceDto>.FailureResult(ErrorConstants.ServiceMessage.ServiceNotFound);
            }

            var dto = _mapper.Map<ServiceDto>(service);
            return ApiResponse<ServiceDto>.SuccessResult(dto);
        }

        public async Task<ApiResponse<ServiceDto>> GetServiceByCodeAsync(
            string code,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(code))
            {
                return ApiResponse<ServiceDto>.FailureResult(ErrorConstants.ServiceMessage.ServiceNotFound);
            }

            var service = await _serviceRepository.GetByCodeAsync(code, cancellationToken);
            if (service == null)
            {
                return ApiResponse<ServiceDto>.FailureResult(ErrorConstants.ServiceMessage.ServiceNotFound);
            }

            var dto = _mapper.Map<ServiceDto>(service);
            return ApiResponse<ServiceDto>.SuccessResult(dto);
        }

        public async Task<ApiResponse<ServiceDto>> CreateServiceAsync(
            CreateServiceRequest request,
            CancellationToken cancellationToken = default)
        {
            if (!RoomTypeConstants.TryNormalize(request.RequiredRoomType, out var normalizedRoomType))
            {
                return ApiResponse<ServiceDto>.FailureResult(ErrorConstants.ServiceMessage.InvalidRoomType);
            }

            if (request.ReferencePrice < 0)
            {
                return ApiResponse<ServiceDto>.FailureResult(ErrorConstants.ServiceMessage.InvalidPrice);
            }

            if (request.EstimatedMinutes.HasValue && request.EstimatedMinutes.Value <= 0)
            {
                return ApiResponse<ServiceDto>.FailureResult(ErrorConstants.ServiceMessage.InvalidEstimatedMinutes);
            }

            var imaging = NormalizeImaging(normalizedRoomType, request.ImagingModality, request.ImagingAreaMode, request.ImagingDefaultArea, request.ImagingAreaOptions);
            if (imaging.Error != null)
            {
                return ApiResponse<ServiceDto>.FailureResult(imaging.Error);
            }

            var normalizedCode = request.ServiceCode.Trim().ToUpperInvariant();
            var isCodeInUse = await _serviceRepository.ExistsByCodeAsync(normalizedCode, null, cancellationToken);
            if (isCodeInUse)
            {
                return ApiResponse<ServiceDto>.FailureResult(ErrorConstants.ServiceMessage.ServiceCodeExist);
            }

            var normalizedName = request.ServiceName.Trim();
            var isNameInUse = await _serviceRepository.ExistsByNameAsync(normalizedName, null, cancellationToken);
            if (isNameInUse)
            {
                return ApiResponse<ServiceDto>.FailureResult(ErrorConstants.ServiceMessage.ServiceNameExist);
            }

            var websiteError = await ValidateWebsiteAsync(request.Website, null, cancellationToken);
            if (websiteError != null)
            {
                return ApiResponse<ServiceDto>.FailureResult(websiteError);
            }

            var service = _mapper.Map<Service>(request);
            if (request.Website != null) ServiceWebsite.Apply(service, request.Website);
            service.ServiceCode = normalizedCode;
            service.ServiceName = request.ServiceName.Trim();
            service.Description = request.Description?.Trim();
            service.RequiredRoomType = normalizedRoomType;
            service.ImagingModality = imaging.Modality;
            service.ImagingAreaMode = imaging.AreaMode;
            service.ImagingDefaultArea = imaging.DefaultArea;
            service.ImagingAreaOptions = imaging.AreaOptions;
            service.HasVariants = request.HasVariants;
            service.CreatedAt = ClinicClock.UtcNow;

            await _serviceRepository.AddAsync(service, cancellationToken);
            await _serviceRepository.SaveChangesAsync(cancellationToken);

            InvalidateActiveServicesCache();

            _logger.LogInformation("New clinic service created: {ServiceName} (Code: {ServiceCode})", service.ServiceName, service.ServiceCode);
            await AuditAsync(AuditConstants.ServiceCreated, service.Id.ToString(), null, ServiceSnapshot(service));

            var dto = _mapper.Map<ServiceDto>(service);
            return ApiResponse<ServiceDto>.SuccessResult(dto, "Service created successfully");
        }

        public async Task<ApiResponse<ServiceDto>> UpdateServiceAsync(
            int id,
            UpdateServiceRequest request,
            CancellationToken cancellationToken = default)
        {
            var service = await _serviceRepository.GetByIdAsync(id, cancellationToken);
            if (service == null)
            {
                return ApiResponse<ServiceDto>.FailureResult(ErrorConstants.ServiceMessage.ServiceNotFound);
            }

            if (!RoomTypeConstants.TryNormalize(request.RequiredRoomType, out var normalizedRoomType))
            {
                return ApiResponse<ServiceDto>.FailureResult(ErrorConstants.ServiceMessage.InvalidRoomType);
            }

            if (request.ReferencePrice < 0)
            {
                return ApiResponse<ServiceDto>.FailureResult(ErrorConstants.ServiceMessage.InvalidPrice);
            }

            if (request.EstimatedMinutes.HasValue && request.EstimatedMinutes.Value <= 0)
            {
                return ApiResponse<ServiceDto>.FailureResult(ErrorConstants.ServiceMessage.InvalidEstimatedMinutes);
            }

            var imaging = NormalizeImaging(normalizedRoomType, request.ImagingModality, request.ImagingAreaMode, request.ImagingDefaultArea, request.ImagingAreaOptions);
            if (imaging.Error != null)
            {
                return ApiResponse<ServiceDto>.FailureResult(imaging.Error);
            }

            var normalizedCode = request.ServiceCode.Trim().ToUpperInvariant();
            var isCodeInUse = await _serviceRepository.ExistsByCodeAsync(normalizedCode, id, cancellationToken);
            if (isCodeInUse)
            {
                return ApiResponse<ServiceDto>.FailureResult(ErrorConstants.ServiceMessage.ServiceCodeExist);
            }

            var normalizedName = request.ServiceName.Trim();
            var isNameInUse = await _serviceRepository.ExistsByNameAsync(normalizedName, id, cancellationToken);
            if (isNameInUse)
            {
                return ApiResponse<ServiceDto>.FailureResult(ErrorConstants.ServiceMessage.ServiceNameExist);
            }

            var websiteError = await ValidateWebsiteAsync(request.Website, id, cancellationToken);
            if (websiteError != null)
            {
                return ApiResponse<ServiceDto>.FailureResult(websiteError);
            }

            // Turning "several variants" off turns all its variants off (the sessions are then set on the service);
            // refused while a variant is still in an appointment not done yet, as when turning one variant off
            var hasVariants = request.HasVariants ?? service.HasVariants;
            var variantsTurnedOff = new List<ServiceVariant>();
            if (service.HasVariants && !hasVariants)
            {
                var today = DateOnly.FromDateTime(ClinicClock.Today);
                foreach (var variant in (await _serviceRepository.GetTrackedVariantsByServiceIdAsync(id, cancellationToken)).Where(v => v.IsActive))
                {
                    if (await _serviceRepository.VariantHasOpenAppointmentsAsync(variant.Id, today, cancellationToken))
                    {
                        return ApiResponse<ServiceDto>.FailureResult(ErrorConstants.ServiceMessage.HasVariantsInUse);
                    }
                    variantsTurnedOff.Add(variant);
                }
            }

            var before = ServiceSnapshot(service);
            var wasActive = service.IsActive;
            if (request.Website != null) ServiceWebsite.Apply(service, request.Website);

            service.ServiceCode = normalizedCode;
            service.ServiceName = request.ServiceName.Trim();
            service.Description = request.Description?.Trim();
            service.ReferencePrice = request.ReferencePrice;
            service.SessionTemplate = ServiceSessionTemplate.Reprice(service.SessionTemplate, request.ReferencePrice);
            service.HasVariants = hasVariants;
            foreach (var variant in variantsTurnedOff)
            {
                variant.IsActive = false;
                variant.UpdatedAt = ClinicClock.UtcNow;
            }
            service.EstimatedMinutes = request.EstimatedMinutes;
            service.RecallIntervalMonths = request.RecallIntervalMonths;
            service.RequiredRoomType = normalizedRoomType;
            service.ImagingModality = imaging.Modality;
            service.ImagingAreaMode = imaging.AreaMode;
            service.ImagingDefaultArea = imaging.DefaultArea;
            service.ImagingAreaOptions = imaging.AreaOptions;
            // Turning it off no longer waits for booked appointments: the desk and the patients are told instead (below)
            var newIsActive = request.IsActive ?? service.IsActive;
            var upcoming = wasActive && !newIsActive
                ? await _serviceRepository.GetUpcomingAppointmentsAsync(service.Id, DateOnly.FromDateTime(ClinicClock.Today), cancellationToken)
                : new List<ServiceUpcomingAppointment>();
            service.IsActive = newIsActive;
            service.UpdatedAt = ClinicClock.UtcNow;

            await _serviceRepository.UpdateAsync(service, cancellationToken);
            await _serviceRepository.SaveChangesAsync(cancellationToken);

            InvalidateActiveServicesCache();

            _logger.LogInformation("Clinic service {ServiceId} updated: {ServiceName} (Code: {ServiceCode})", id, service.ServiceName, service.ServiceCode);
            await AuditAsync(AuditConstants.ServiceUpdated, service.Id.ToString(), before, ServiceSnapshot(service));
            foreach (var variant in variantsTurnedOff)
            {
                await AuditAsync(AuditConstants.ServiceVariantDeactivated, VariantEntityId(variant), new { IsActive = true }, new { IsActive = false });
            }
            if (wasActive != service.IsActive)
            {
                await AuditAsync(service.IsActive ? AuditConstants.ServiceActivated : AuditConstants.ServiceDeactivated, service.Id.ToString(),
                    new { IsActive = wasActive }, new { IsActive = service.IsActive, UpcomingAppointmentCount = upcoming.Count });
            }
            if (!service.IsActive && wasActive)
            {
                await NotifyDeactivatedAsync(service, upcoming, cancellationToken);
            }

            var dto = _mapper.Map<ServiceDto>(service);
            return ApiResponse<ServiceDto>.SuccessResult(dto, "Service updated successfully");
        }

        public async Task<ApiResponse<ServiceDto>> SaveSessionTemplateAsync(
            int id,
            SaveServiceSessionTemplateRequest request,
            CancellationToken cancellationToken = default)
        {
            var service = await _serviceRepository.GetByIdAsync(id, cancellationToken);
            if (service == null)
            {
                return ApiResponse<ServiceDto>.FailureResult(ErrorConstants.ServiceMessage.ServiceNotFound);
            }

            if (service.HasVariants)
            {
                return ApiResponse<ServiceDto>.FailureResult(ErrorConstants.ServiceMessage.SessionTemplateByVariant);
            }

            // X-ray services are ordered during a visit, never planned in sessions
            if (service.RequiredRoomType == RoomTypeConstants.XRay)
            {
                return ApiResponse<ServiceDto>.FailureResult(ErrorConstants.ServiceMessage.SessionTemplateNotForImaging);
            }

            var error = ServiceSessionTemplate.Validate(request.Sessions, service.ReferencePrice);
            if (error != null)
            {
                return ApiResponse<ServiceDto>.FailureResult(error);
            }

            // Plans already made keep their sessions and costs: the template is only read when a service is planned
            var before = ServiceSessionTemplate.Read(service.SessionTemplate);
            service.SessionTemplate = ServiceSessionTemplate.Write(ServiceSessionTemplate.FromPercent(request.Sessions, service.ReferencePrice));
            service.UpdatedAt = ClinicClock.UtcNow;

            await _serviceRepository.UpdateAsync(service, cancellationToken);
            await _serviceRepository.SaveChangesAsync(cancellationToken);

            InvalidateActiveServicesCache();

            _logger.LogInformation("Treatment template of clinic service {ServiceId} saved: {SessionCount} sessions", id, request.Sessions.Count);
            await AuditAsync(AuditConstants.ServiceSessionTemplateUpdated, service.Id.ToString(),
                new { Sessions = before }, new { Sessions = ServiceSessionTemplate.Read(service.SessionTemplate) });

            var dto = _mapper.Map<ServiceDto>(service);
            return ApiResponse<ServiceDto>.SuccessResult(dto, ErrorConstants.ServiceMessage.SessionTemplateSaved);
        }

        public async Task<ApiResponse<ServiceVariantDto>> SaveVariantSessionTemplateAsync(
            int serviceId,
            int variantId,
            SaveServiceSessionTemplateRequest request,
            CancellationToken cancellationToken = default)
        {
            var variant = await _serviceRepository.GetVariantByIdAsync(serviceId, variantId, cancellationToken);
            if (variant == null)
            {
                return ApiResponse<ServiceVariantDto>.FailureResult(ErrorConstants.ServiceVariantMessage.VariantNotFound);
            }

            var error = ServiceSessionTemplate.Validate(request.Sessions, variant.ReferencePrice);
            if (error != null)
            {
                return ApiResponse<ServiceVariantDto>.FailureResult(error);
            }

            // Plans already made keep their sessions and costs: the template is only read when a variant is planned
            var before = ServiceSessionTemplate.Read(variant.SessionTemplate);
            variant.SessionTemplate = ServiceSessionTemplate.Write(ServiceSessionTemplate.FromPercent(request.Sessions, variant.ReferencePrice));
            variant.UpdatedAt = ClinicClock.UtcNow;

            await _serviceRepository.SaveChangesAsync(cancellationToken);

            InvalidateActiveServicesCache();

            _logger.LogInformation("Treatment template of variant {VariantId} (service {ServiceId}) saved: {SessionCount} sessions", variantId, serviceId, request.Sessions.Count);
            await AuditAsync(AuditConstants.ServiceSessionTemplateUpdated, VariantEntityId(variant),
                new { Sessions = before }, new { Sessions = ServiceSessionTemplate.Read(variant.SessionTemplate) });

            return ApiResponse<ServiceVariantDto>.SuccessResult(_mapper.Map<ServiceVariantDto>(variant), ErrorConstants.ServiceMessage.SessionTemplateSaved);
        }

        public async Task<ApiResponse<ServiceDto>> ToggleServiceStatusAsync(
            int id,
            bool isActive,
            CancellationToken cancellationToken = default)
        {
            var service = await _serviceRepository.GetByIdAsync(id, cancellationToken);
            if (service == null)
            {
                return ApiResponse<ServiceDto>.FailureResult(ErrorConstants.ServiceMessage.ServiceNotFound);
            }

            if (service.IsActive == isActive)
            {
                var unchangedDto = _mapper.Map<ServiceDto>(service);
                var unchangedStatusText = isActive ? "activated" : "deactivated";
                return ApiResponse<ServiceDto>.SuccessResult(unchangedDto, $"Service {unchangedStatusText} successfully");
            }

            // Turning it off is allowed even when booked appointments use it (the manager was warned with their count);
            // the appointments stay as they are and the desk and the patients are told so the desk can follow up
            var upcoming = !isActive
                ? await _serviceRepository.GetUpcomingAppointmentsAsync(service.Id, DateOnly.FromDateTime(ClinicClock.Today), cancellationToken)
                : new List<ServiceUpcomingAppointment>();

            service.IsActive = isActive;
            service.UpdatedAt = ClinicClock.UtcNow;

            // The service's switch covers all its types: off turns every type off, on turns every type on. One type
            // alone is switched in the types table.
            foreach (var variant in await _serviceRepository.GetTrackedVariantsByServiceIdAsync(service.Id, cancellationToken))
            {
                if (variant.IsActive == isActive) continue;
                variant.IsActive = isActive;
                variant.UpdatedAt = service.UpdatedAt;
            }

            await _serviceRepository.UpdateAsync(service, cancellationToken);
            await _serviceRepository.SaveChangesAsync(cancellationToken);

            InvalidateActiveServicesCache();

            _logger.LogInformation("Clinic service {ServiceId} ({ServiceName}) status toggled to {IsActive}.", id, service.ServiceName, isActive);
            await AuditAsync(isActive ? AuditConstants.ServiceActivated : AuditConstants.ServiceDeactivated, service.Id.ToString(),
                new { IsActive = !isActive }, new { IsActive = isActive, UpcomingAppointmentCount = upcoming.Count });
            if (!isActive)
            {
                await NotifyDeactivatedAsync(service, upcoming, cancellationToken);
            }

            var dto = _mapper.Map<ServiceDto>(service);
            var statusText = isActive ? "activated" : "deactivated";
            return ApiResponse<ServiceDto>.SuccessResult(dto, $"Service {statusText} successfully");
        }

        public async Task<ApiResponse<ServiceDeactivationImpactDto>> GetDeactivationImpactAsync(
            int id,
            CancellationToken cancellationToken = default)
        {
            var service = await _serviceRepository.GetByIdAsync(id, asNoTracking: true, cancellationToken);
            if (service == null)
            {
                return ApiResponse<ServiceDeactivationImpactDto>.FailureResult(ErrorConstants.ServiceMessage.ServiceNotFound);
            }

            var upcoming = await _serviceRepository.GetUpcomingAppointmentsAsync(id, DateOnly.FromDateTime(ClinicClock.Today), cancellationToken);
            return ApiResponse<ServiceDeactivationImpactDto>.SuccessResult(new ServiceDeactivationImpactDto
            {
                ServiceId = id,
                UpcomingAppointmentCount = upcoming.Count
            });
        }

        public Task<ApiResponse<ServiceDto>> DeactivateServiceAsync(
            int id,
            CancellationToken cancellationToken = default)
        {
            return ToggleServiceStatusAsync(id, false, cancellationToken);
        }

        public Task<ApiResponse<ServiceDto>> ActivateServiceAsync(
            int id,
            CancellationToken cancellationToken = default)
        {
            return ToggleServiceStatusAsync(id, true, cancellationToken);
        }

        public async Task<ApiResponse<bool>> DeleteServiceAsync(
            int id,
            CancellationToken cancellationToken = default)
        {
            var service = await _serviceRepository.GetByIdAsync(id, cancellationToken);
            if (service == null)
            {
                return ApiResponse<bool>.FailureResult(ErrorConstants.ServiceMessage.ServiceNotFound);
            }

            var isInUse = await _serviceRepository.IsServiceInUseAsync(id, cancellationToken);
            if (isInUse)
            {
                _logger.LogWarning("Service {ServiceId} ({ServiceName}) is in use and cannot be hard-deleted.", id, service.ServiceName);
                return ApiResponse<bool>.FailureResult(ErrorConstants.ServiceMessage.ServiceInUse);
            }

            await _serviceRepository.DeleteAsync(service, cancellationToken);
            await _serviceRepository.SaveChangesAsync(cancellationToken);

            InvalidateActiveServicesCache();

            _logger.LogInformation("Clinic service {ServiceId} ({ServiceName}) deleted successfully.", id, service.ServiceName);

            return ApiResponse<bool>.SuccessResult(true, "Service deleted successfully");
        }

        public async Task<ApiResponse<IReadOnlyList<ServiceVariantDto>>> GetVariantsAsync(
            int serviceId,
            CancellationToken cancellationToken = default)
        {
            var service = await _serviceRepository.GetByIdAsync(serviceId, asNoTracking: true, cancellationToken);
            if (service == null)
            {
                return ApiResponse<IReadOnlyList<ServiceVariantDto>>.FailureResult(ErrorConstants.ServiceMessage.ServiceNotFound);
            }

            var variants = await _serviceRepository.GetVariantsByServiceIdAsync(serviceId, cancellationToken);
            var dtos = _mapper.Map<List<ServiceVariantDto>>(variants);
            return ApiResponse<IReadOnlyList<ServiceVariantDto>>.SuccessResult(dtos.AsReadOnly());
        }

        public async Task<ApiResponse<ServiceVariantDto>> CreateVariantAsync(
            int serviceId,
            SaveServiceVariantRequest request,
            CancellationToken cancellationToken = default)
        {
            var service = await _serviceRepository.GetByIdAsync(serviceId, asNoTracking: true, cancellationToken);
            if (service == null)
            {
                return ApiResponse<ServiceVariantDto>.FailureResult(ErrorConstants.ServiceMessage.ServiceNotFound);
            }

            var error = ValidateVariant(request);
            if (error != null)
            {
                return ApiResponse<ServiceVariantDto>.FailureResult(error);
            }

            var normalizedCode = request.VariantCode.Trim().ToUpperInvariant();
            if (await _serviceRepository.VariantCodeExistsAsync(normalizedCode, null, cancellationToken))
            {
                return ApiResponse<ServiceVariantDto>.FailureResult(ErrorConstants.ServiceVariantMessage.VariantCodeExist);
            }

            // Adding a variant makes it a service with several variants (its sessions are then set on each variant)
            if (!service.HasVariants && await _serviceRepository.GetByIdAsync(serviceId, cancellationToken) is { } tracked)
            {
                tracked.HasVariants = true;
                tracked.UpdatedAt = ClinicClock.UtcNow;
            }

            var variant = new ServiceVariant
            {
                ServiceId = serviceId,
                VariantCode = normalizedCode,
                VariantName = request.VariantName.Trim(),
                Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
                ReferencePrice = request.ReferencePrice,
                EstimatedMinutes = request.EstimatedMinutes,
                DisplayOrder = request.DisplayOrder,
                IsActive = request.IsActive ?? true,
                CreatedAt = ClinicClock.UtcNow
            };

            await _serviceRepository.AddVariantAsync(variant, cancellationToken);
            await _serviceRepository.SaveChangesAsync(cancellationToken);

            _logger.LogInformation("Variant {VariantCode} created for service {ServiceId}", variant.VariantCode, serviceId);
            await AuditAsync(AuditConstants.ServiceVariantCreated, VariantEntityId(variant), null, VariantSnapshot(variant));

            return ApiResponse<ServiceVariantDto>.SuccessResult(_mapper.Map<ServiceVariantDto>(variant), "Variant created successfully");
        }

        public async Task<ApiResponse<ServiceVariantDto>> UpdateVariantAsync(
            int serviceId,
            int variantId,
            SaveServiceVariantRequest request,
            CancellationToken cancellationToken = default)
        {
            var variant = await _serviceRepository.GetVariantByIdAsync(serviceId, variantId, cancellationToken);
            if (variant == null)
            {
                return ApiResponse<ServiceVariantDto>.FailureResult(ErrorConstants.ServiceVariantMessage.VariantNotFound);
            }

            var error = ValidateVariant(request);
            if (error != null)
            {
                return ApiResponse<ServiceVariantDto>.FailureResult(error);
            }

            var normalizedCode = request.VariantCode.Trim().ToUpperInvariant();
            if (await _serviceRepository.VariantCodeExistsAsync(normalizedCode, variantId, cancellationToken))
            {
                return ApiResponse<ServiceVariantDto>.FailureResult(ErrorConstants.ServiceVariantMessage.VariantCodeExist);
            }

            var newIsActive = request.IsActive ?? variant.IsActive;
            if (!variant.IsActive && newIsActive && !await HasVariantsAsync(serviceId, cancellationToken))
            {
                return ApiResponse<ServiceVariantDto>.FailureResult(ErrorConstants.ServiceMessage.VariantsNotEnabled);
            }
            if (variant.IsActive && !newIsActive
                && await _serviceRepository.VariantHasOpenAppointmentsAsync(variantId, DateOnly.FromDateTime(ClinicClock.Today), cancellationToken))
            {
                return ApiResponse<ServiceVariantDto>.FailureResult(ErrorConstants.ServiceVariantMessage.HasOpenAppointments);
            }

            var before = VariantSnapshot(variant);
            var wasActive = variant.IsActive;

            // Booked appointments keep the price and duration they were booked with, so changing them here is safe
            variant.VariantCode = normalizedCode;
            variant.VariantName = request.VariantName.Trim();
            variant.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
            variant.ReferencePrice = request.ReferencePrice;
            variant.SessionTemplate = ServiceSessionTemplate.Reprice(variant.SessionTemplate, request.ReferencePrice);
            variant.EstimatedMinutes = request.EstimatedMinutes;
            variant.DisplayOrder = request.DisplayOrder;
            variant.IsActive = newIsActive;
            variant.UpdatedAt = ClinicClock.UtcNow;

            await _serviceRepository.SaveChangesAsync(cancellationToken);

            _logger.LogInformation("Variant {VariantId} of service {ServiceId} updated", variantId, serviceId);
            await AuditAsync(AuditConstants.ServiceVariantUpdated, VariantEntityId(variant), before, VariantSnapshot(variant));
            if (wasActive != variant.IsActive)
            {
                await AuditAsync(variant.IsActive ? AuditConstants.ServiceVariantActivated : AuditConstants.ServiceVariantDeactivated,
                    VariantEntityId(variant), new { IsActive = wasActive }, new { IsActive = variant.IsActive });
            }

            return ApiResponse<ServiceVariantDto>.SuccessResult(_mapper.Map<ServiceVariantDto>(variant), "Variant updated successfully");
        }

        public async Task<ApiResponse<ServiceVariantDto>> ToggleVariantStatusAsync(
            int serviceId,
            int variantId,
            bool isActive,
            CancellationToken cancellationToken = default)
        {
            var variant = await _serviceRepository.GetVariantByIdAsync(serviceId, variantId, cancellationToken);
            if (variant == null)
            {
                return ApiResponse<ServiceVariantDto>.FailureResult(ErrorConstants.ServiceVariantMessage.VariantNotFound);
            }

            var statusText = isActive ? "activated" : "deactivated";
            if (variant.IsActive == isActive)
            {
                return ApiResponse<ServiceVariantDto>.SuccessResult(_mapper.Map<ServiceVariantDto>(variant), $"Variant {statusText} successfully");
            }

            // A variant is turned on only while the service has "several variants"
            if (isActive && !await HasVariantsAsync(serviceId, cancellationToken))
            {
                return ApiResponse<ServiceVariantDto>.FailureResult(ErrorConstants.ServiceMessage.VariantsNotEnabled);
            }

            // Same rule as the service: unfinished appointments must not point at a variant nobody can book
            if (!isActive && await _serviceRepository.VariantHasOpenAppointmentsAsync(variantId, DateOnly.FromDateTime(ClinicClock.Today), cancellationToken))
            {
                return ApiResponse<ServiceVariantDto>.FailureResult(ErrorConstants.ServiceVariantMessage.HasOpenAppointments);
            }

            variant.IsActive = isActive;
            variant.UpdatedAt = ClinicClock.UtcNow;
            await _serviceRepository.SaveChangesAsync(cancellationToken);

            _logger.LogInformation("Variant {VariantId} of service {ServiceId} status toggled to {IsActive}", variantId, serviceId, isActive);
            await AuditAsync(isActive ? AuditConstants.ServiceVariantActivated : AuditConstants.ServiceVariantDeactivated,
                VariantEntityId(variant), new { IsActive = !isActive }, new { IsActive = isActive });

            return ApiResponse<ServiceVariantDto>.SuccessResult(_mapper.Map<ServiceVariantDto>(variant), $"Variant {statusText} successfully");
        }

        private async Task<bool> HasVariantsAsync(int serviceId, CancellationToken cancellationToken) =>
            (await _serviceRepository.GetByIdAsync(serviceId, asNoTracking: true, cancellationToken))?.HasVariants == true;

        public async Task<ApiResponse<bool>> DeleteVariantAsync(
            int serviceId,
            int variantId,
            CancellationToken cancellationToken = default)
        {
            var variant = await _serviceRepository.GetVariantByIdAsync(serviceId, variantId, cancellationToken);
            if (variant == null)
            {
                return ApiResponse<bool>.FailureResult(ErrorConstants.ServiceVariantMessage.VariantNotFound);
            }

            // A variant that was ever booked stays for history; the manager turns it off instead
            if (await _serviceRepository.IsVariantInUseAsync(variantId, cancellationToken))
            {
                return ApiResponse<bool>.FailureResult(ErrorConstants.ServiceVariantMessage.VariantInUse);
            }

            await _serviceRepository.DeleteVariantAsync(variant, cancellationToken);
            await _serviceRepository.SaveChangesAsync(cancellationToken);

            _logger.LogInformation("Variant {VariantId} of service {ServiceId} deleted", variantId, serviceId);

            return ApiResponse<bool>.SuccessResult(true, "Variant deleted successfully");
        }

        // Policy NONE (or left out) clears the percent and purpose; ALLOWED / REQUIRED need a percent above 0, up to 100
        // Imaging settings of a service: kept only for an X-ray room service with a device modality, all empty otherwise
        private static (string? Error, string? Modality, string? AreaMode, string? DefaultArea, string? AreaOptions) NormalizeImaging(
            string? roomType, string? modality, string? areaMode, string? defaultArea, string? areaOptions)
        {
            if (roomType != RoomTypeConstants.XRay || string.IsNullOrWhiteSpace(modality))
            {
                return (null, null, null, null, null);
            }

            var normalizedModality = ImagingServiceConstants.Modalities
                .FirstOrDefault(m => string.Equals(m, modality.Trim(), StringComparison.OrdinalIgnoreCase));
            if (normalizedModality == null)
            {
                return (ErrorConstants.ServiceMessage.ImagingModalityInvalid, null, null, null, null);
            }

            var normalizedMode = ImagingServiceConstants.AreaModes
                .FirstOrDefault(m => string.Equals(m, areaMode?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (normalizedMode == null)
            {
                return (ErrorConstants.ServiceMessage.ImagingAreaModeInvalid, null, null, null, null);
            }

            var area = string.IsNullOrWhiteSpace(defaultArea) ? null : defaultArea.Trim();
            var options = ImagingServiceConstants.SplitOptions(areaOptions);
            if (normalizedMode == ImagingServiceConstants.AreaFixed && area == null)
            {
                return (ErrorConstants.ServiceMessage.ImagingDefaultAreaRequired, null, null, null, null);
            }

            if (normalizedMode == ImagingServiceConstants.AreaSides && options.Count == 0)
            {
                return (ErrorConstants.ServiceMessage.ImagingAreaOptionsRequired, null, null, null, null);
            }

            if (normalizedMode == ImagingServiceConstants.AreaTeeth)
            {
                options = options.Select(o => o.ToUpperInvariant()).Distinct().ToList();
                if (options.Any(o => !ImagingServiceConstants.Jaws.Contains(o)))
                {
                    return (ErrorConstants.ServiceMessage.ImagingJawsInvalid, null, null, null, null);
                }
            }

            var joined = normalizedMode == ImagingServiceConstants.AreaFixed || options.Count == 0
                ? null
                : string.Join(ImagingServiceConstants.OptionSeparator, options);
            return (null, normalizedModality, normalizedMode, area, joined);
        }


        private static string? ValidateVariant(SaveServiceVariantRequest request)
        {
            if (request.ReferencePrice < 0)
            {
                return ErrorConstants.ServiceVariantMessage.InvalidPrice;
            }

            if (request.EstimatedMinutes.HasValue && request.EstimatedMinutes.Value <= 0)
            {
                return ErrorConstants.ServiceVariantMessage.InvalidEstimatedMinutes;
            }

            if (request.DisplayOrder < 0)
            {
                return ErrorConstants.ServiceVariantMessage.InvalidDisplayOrder;
            }

            return null;
        }

        private void InvalidateActiveServicesCache()
        {
            _cache?.Remove(ActiveServicesCacheKey);
        }

        // The services of the public website, read by every visitor
        public async Task<ApiResponse<List<WebsiteServiceResponse>>> GetWebsiteServicesAsync(CancellationToken cancellationToken = default)
        {
            var services = await _serviceRepository.GetWebsiteServicesAsync(cancellationToken);
            return ApiResponse<List<WebsiteServiceResponse>>.SuccessResult(services.Select(ServiceWebsite.ToResponse).ToList());
        }

        private async Task<string?> ValidateWebsiteAsync(ServiceWebsiteDto? website, int? serviceId, CancellationToken cancellationToken)
        {
            if (website == null) return null;
            var error = ServiceWebsite.Validate(website);
            if (error != null) return error;
            var slug = ServiceWebsite.NormalizeSlug(website.Slug);
            return slug != null && await _serviceRepository.ExistsBySlugAsync(slug, serviceId, cancellationToken)
                ? ErrorConstants.ServiceMessage.WebsiteSlugExist
                : null;
        }

        private Task AuditAsync(string action, string entityId, object? oldValues, object? newValues) =>
            _auditLog == null
                ? Task.CompletedTask
                : _auditLog.LogAsync(action, AuditConstants.ServiceEntity, entityId, oldValues, newValues);

        // Variants are logged under their service so the manager finds them with the "Dịch vụ" filter
        private static string VariantEntityId(ServiceVariant variant) => $"{variant.ServiceId}/{variant.Id}";

        private static object ServiceSnapshot(Service service) => new
        {
            service.ServiceCode,
            service.ServiceName,
            service.Description,
            service.ReferencePrice,
            service.EstimatedMinutes,
            service.RecallIntervalMonths,
            service.RequiredRoomType,
            service.ImagingModality,
            service.ImagingAreaMode,
            service.ImagingDefaultArea,
            service.ImagingAreaOptions,
            service.IsActive,
            service.ShowOnWebsite,
            service.Slug,
            service.WebsiteOrder,
            service.ImageUrl,
            service.WebsiteDetails,
            service.WebsiteBenefits,
            service.WebsiteSteps
        };

        private static object VariantSnapshot(ServiceVariant variant) => new
        {
            variant.VariantCode,
            variant.VariantName,
            variant.Description,
            variant.ReferencePrice,
            variant.EstimatedMinutes,
            variant.DisplayOrder,
            variant.IsActive
        };

        // One notification to the desk with the count, one to each patient whose booked appointment uses the service.
        // Nothing is sent when no appointment is affected. Notifications never fail the switch (NotificationService logs)
        private async Task NotifyDeactivatedAsync(Service service, IReadOnlyCollection<ServiceUpcomingAppointment> upcoming, CancellationToken cancellationToken)
        {
            if (_notifications == null || upcoming.Count == 0) return;

            var name = service.ServiceName?.Trim() ?? string.Empty;
            await _notifications.NotifyRolesAsync(new[] { RoleConstants.ReceptionistRole },
                new NotificationContent(NotificationConstants.Text.ServiceDeactivatedForDeskTitle,
                    string.Format(NotificationConstants.Text.ServiceDeactivatedForDeskMessage, name, upcoming.Count)),
                cancellationToken: cancellationToken);

            foreach (var appointment in upcoming)
            {
                var time = appointment.TimeSlotStart.HasValue ? $"lúc {appointment.TimeSlotStart.Value.ToString("HH:mm")} " : string.Empty;
                await _notifications.NotifyPatientAsync(appointment.PatientId,
                    new NotificationContent(NotificationConstants.Text.ServiceDeactivatedForPatientTitle,
                        string.Format(NotificationConstants.Text.ServiceDeactivatedForPatientMessage, name, time, appointment.AppointmentDate.ToString("dd/MM/yyyy")),
                        NotificationConstants.Reference.Appointment, appointment.AppointmentId.ToString()),
                    cancellationToken);
            }
        }
    }
}
