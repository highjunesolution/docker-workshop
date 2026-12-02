using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using workshop12_api.Data;
using workshop12_api.Models;

namespace workshop12_api.Controllers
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
        public async Task<ActionResult<IEnumerable<Employee>>> GetAll()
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
        public async Task<ActionResult<Employee?>> GetById([FromRoute] int id)
        {
            var employee = await _db.Employees.FindAsync(id);

            if (employee is null)
            {
                return NotFound();
            }

            return Ok(employee);
        }


        [HttpPut("{id:int}")]
        public async Task<ActionResult<Employee>> Put([FromRoute] int id, [FromBody] Employee request)
        {
            var employee = await _db.Employees.FirstOrDefaultAsync(e=>e.Id == id);

            if(employee is null)
            {
                return NotFound();
            }

            employee.EmployeeCode = request.EmployeeCode;
            employee.Name = request.Name;
            employee.Department = request.Department;
            employee.Email = request.Email;

            await _db.SaveChangesAsync();

            return Ok(employee);
        }

    }
}
