using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using workshop13_nginx_reverse_proxy.Data;
using workshop13_nginx_reverse_proxy.Models;

namespace workshop13_nginx_reverse_proxy.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class EmployeesController : ControllerBase
    {
        private readonly AppDbContext _db;

        public EmployeesController(AppDbContext db)
        {
            _db = db;
        }

        [HttpGet]
        public async Task<ActionResult<List<Employee>>> GetAll()
        {
            var employees = await _db.Employees.AsNoTracking().OrderBy(x => x.Id).ToListAsync();
            return Ok(employees);
        }

        [HttpPost]
        public async Task<ActionResult<Employee>> Post([FromBody] Employee employee)
        {
            _db.Employees.Add(employee);
            await _db.SaveChangesAsync();

            return CreatedAtAction(nameof(GetById), new { id = employee.Id }, employee);
        }

        [HttpGet("{id:int}")]
        public async Task<ActionResult<Employee>> GetById([FromRoute] int id)
        {
            var employee = await _db.Employees.FindAsync(id);
            if (employee is null)
            {
                return NotFound();
            }

            return Ok(employee);
        }

        [HttpPut("{id:int}")]
        public async Task<IActionResult> Put([FromRoute] int id, [FromBody] Employee request)
        {
            var employee = await _db.Employees.FindAsync(id);
            if (employee is null)
            {
                return NotFound();
            }

            employee.Name = request.Name;
            employee.EmployeeCode = request.EmployeeCode;
            employee.Department = request.Department;
            employee.Email = request.Email;
            await _db.SaveChangesAsync();
            return Ok(employee);
        }
    }
}
