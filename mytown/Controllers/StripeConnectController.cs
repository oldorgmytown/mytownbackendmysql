using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;
using mytown.Services.Interfaces;

namespace mytown.Controllers
{
    [ApiController]
    [Route("api/stripe-connect")]
    public class StripeConnectController : ControllerBase
    {
        private readonly IStripeConnectService _stripeConnect;
        private readonly IWebHostEnvironment _env;

        public StripeConnectController(IStripeConnectService stripeConnect, IWebHostEnvironment env)
        {
            _stripeConnect = stripeConnect;
            _env = env;
        }

        // TEMPORARY: local testing only, until we use the login token
        [HttpPost("onboarding-link/{busRegId:int}")]
        public async Task<IActionResult> CreateOnboardingLink(int busRegId)
        {
            //if (!_env.IsDevelopment())
            //    return NotFound();

            try
            {
                var url = await _stripeConnect.CreateOnboardingLinkAsync(busRegId);
                return Ok(new { url });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (Stripe.StripeException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }
    }
}