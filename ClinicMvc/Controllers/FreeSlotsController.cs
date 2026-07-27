using ClinicMvc.Models;
using ClinicMvc.Repositories;
using ClinicMvc.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClinicMvc.Controllers;

/// <summary>
/// Контролер за приказ на слободни термини на административниот/докторскиот панел.
/// Достапен и за Administrator и за Doctor.
///
/// Слободните термини се пресметуваат ДИНАМИЧКИ - стандардно работно време
/// (SlotSchedule: 08:00-16:00, на секои 30 минути) минус времињата кои веќе се
/// закажани за избраниот доктор на избраниот датум. Не постојат посебни "слободни"
/// редови во базата.
/// </summary>
[Authorize(Roles = "Administrator,Doctor")]
public class FreeSlotsController : Controller
{
    private readonly IAppointmentService  _appointmentService;
    private readonly IDoctorRepository    _doctorRepository;

    public FreeSlotsController(IAppointmentService appointmentService, IDoctorRepository doctorRepository)
    {
        _appointmentService = appointmentService;
        _doctorRepository   = doctorRepository;
    }

    /// <summary>
    /// GET: /FreeSlots/LoadSlots
    /// Ги враќа слободните времиња според филтрите. Ако е избран конкретен доктор и датум,
    /// ги пресметува неговите слободни времиња. Ако е избрана само специјалност (без
    /// конкретен доктор), ги прикажува слободните времиња за секој доктор од таа специјалност.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> LoadSlots(FreeSlotsFilter filter)
    {
        var date = filter.Date ?? DateTime.Today;

        var doctors = (await _doctorRepository.GetAllAsync()).Where(d => d.IsActive);
        if (filter.DoctorId.HasValue)
            doctors = doctors.Where(d => d.Id == filter.DoctorId.Value);
        if (!string.IsNullOrWhiteSpace(filter.Specialty))
            doctors = doctors.Where(d => d.Specialty == filter.Specialty);

        var result = new List<FreeSlot>();
        foreach (var doctor in doctors)
        {
            var freeTimes = await _appointmentService.GetFreeTimesAsync(doctor.Id, date);
            result.AddRange(freeTimes.Select(t => new FreeSlot
            {
                DoctorId = doctor.Id,
                DoctorName = doctor.FullName,
                DoctorSpecialty = doctor.Specialty,
                Date = date,
                Time = t
            }));
        }

        return PartialView("_FreeSlotsTable", result.OrderBy(s => s.DoctorName).ThenBy(s => s.Time));
    }
}
