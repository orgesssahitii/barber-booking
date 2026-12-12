using BarberBooking.Application.Media;

namespace BarberBooking.Application.Shops.GetPublicShop;

/// <summary>What the public website and booking widget may know about a shop.</summary>
public sealed record PublicShopDto(
    string Slug,
    string Name,
    string TimeZone,
    string? Phone,
    string? Email,
    string? Address,
    double? Latitude,
    double? Longitude,
    string? DescriptionSq,
    string? DescriptionEn,
    string? InstagramUrl,
    string? FacebookUrl,
    string? TikTokUrl,
    string? HeroImageUrl,
    IReadOnlyList<PublicOpeningHoursDto> OpeningHours,
    IReadOnlyList<PublicDepartmentDto> Departments,
    // Uploaded by the owner; null = the default brand files / the placeholder hero (HeroImageUrl).
    PublicImageDto? Logo = null,
    PublicImageDto? LogoMark = null,
    PublicImageDto? Hero = null);

public sealed record PublicOpeningHoursDto(DayOfWeek DayOfWeek, TimeOnly OpenTime, TimeOnly CloseTime);

public sealed record PublicDepartmentDto(
    int Id,
    string Name,
    string? NameEn,
    int SortOrder,
    IReadOnlyList<PublicServiceDto> Services,
    IReadOnlyList<PublicStaffDto> Staff);

/// <summary>
/// A bookable service. BufferAfterMinutes is internal and deliberately not exposed.
/// StaffIds: the active staff members who offer it (the booking widget's staff step).
/// </summary>
public sealed record PublicServiceDto(
    int Id,
    string Name,
    string? NameEn,
    string? Description,
    string? DescriptionEn,
    int DurationMinutes,
    decimal Price,
    IReadOnlyList<int> StaffIds);

public sealed record PublicStaffDto(int Id, string DisplayName, string Color);
