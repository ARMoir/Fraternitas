using System.ComponentModel.DataAnnotations;

namespace Fraternitas.Data;

public sealed class WeeklyFormation
{
    [Key, MaxLength(10)] public string WeekStart { get; set; } = "";
    [MaxLength(200)] public string Title { get; set; } = "";
    [MaxLength(80)] public string Season { get; set; } = "";
    [MaxLength(20)] public string Color { get; set; } = "";
    [MaxLength(1)] public string SundayCycle { get; set; } = "";
    [MaxLength(200)] public string Theme { get; set; } = "";
    [MaxLength(1000)] public string Practice { get; set; } = "";
    public string ReadingsJson { get; set; } = "[]";
}
