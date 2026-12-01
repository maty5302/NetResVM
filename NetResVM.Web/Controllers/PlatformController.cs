using BusinessLayer.DTOs;
using BusinessLayer.Enum;
using BusinessLayer.Interface;
using BusinessLayer.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using SimpleLogger;

namespace NetResVM.Web.Controllers
{
    /// <summary>
    /// Provides an ASP.NET MVC controller for managing and interacting with virtualization platforms, servers, and labs.
    /// Allows users to view, import, export, manage, and control labs on various supported
    /// servers through a web interface.
    /// </summary>
    public class PlatformController : Controller
    {
        private readonly SimpleLogger.ILogger _logger = FileLogger.Instance;
        private readonly IPlatformManager _platformManager;
        private readonly ServerService _serverService;
        private readonly UserService _userService;
        private readonly UserLabOwnershipService _userLabOwnership;
        private readonly ReservationService _reservationService;
        private readonly IStringLocalizer<SharedResource> _localizer;

        public PlatformController(IPlatformManager platformManager, ServerService serverService, UserService userService, UserLabOwnershipService userLabOwnership, ReservationService reservationService, IStringLocalizer<SharedResource> localizer)
        {
            _platformManager = platformManager;
            _serverService = serverService;
            _userService = userService;
            _userLabOwnership = userLabOwnership;
            _reservationService = reservationService;
            _localizer = localizer;
        }

        /// <summary>
        /// Redirects the user to the lab list page for the specified server, or to the login page if the user is not
        /// authenticated.
        /// </summary>
        /// <remarks>If the user is not authenticated, an error message is set in TempData before
        /// redirecting to the login page.</remarks>
        /// <param name="serverId">The unique identifier of the server for which to display the lab list.</param>
        /// <returns>A redirect result to the lab list page if the user is authenticated; otherwise, a redirect result to the
        /// login page.</returns>
        public IActionResult Index(int serverId)
        {
            if (User.Identity != null && !User.Identity.IsAuthenticated)
            {
                TempData["ErrorMessage"] = _localizer["AccessDenied"].Value;
                return RedirectToAction("Index", "Login");
            }
            return RedirectToAction("LabList", "Platform", new { serverId = serverId });
        }


        /// <summary>
        /// Displays a list of labs available on the specified server.
        /// </summary>
        /// <remarks>If the user is not authenticated, the method redirects to the login page. If the
        /// server is not found or the platform is unsupported, or if authentication fails, an error message is set and
        /// the user is redirected to the home page. The returned view contains the list of labs for the specified
        /// server, or an empty list if no labs are found.</remarks>
        /// <param name="serverId">The unique identifier of the server from which to retrieve the list of labs.</param>
        /// <returns>An <see cref="IActionResult"/> that renders the lab list view if successful; otherwise, a redirect to the
        /// appropriate page with an error message if the server is not found, authentication fails, or the platform is
        /// unsupported.</returns>
        public async Task<IActionResult> LabList(int serverId)
        {
            if (User.Identity != null && !User.Identity.IsAuthenticated)
            {
                return RedirectToAction("Index", "Login");
            }

            var server = _serverService.GetServerById(serverId);
            if (server == null)
            {
                TempData["ErrorMessage"] = _localizer["ServerNotFound"].Value;
                return RedirectToAction("Index", "Home");
            }
            var online = await _serverService.IsServerOnlineAsync(server.IpAddress);
            if(!online)
            {
                TempData["ErrorMessage"] = _localizer["ServerOffline"].Value;
                return RedirectToAction("Index", "Home");
            }
            try
            {
                if (server.Platform == PlatformType.Unknown)
                {
                    TempData["ErrorMessage"] = _localizer["UnsupportedPlatform"].Value;
                    return RedirectToAction("Index", "Home");
                }
                IVirtualizationAdapter adapter = _platformManager.GetAdapter(server.Platform);
                
                var response = await adapter.AuthenticateAsync(server.Id);
                if (!response.Valid)
                {
                    TempData["ErrorMessage"] = $"{_localizer["AuthFailed"].Value} {response.Message}";
                    return RedirectToAction("Index", "Home");
                }

                var labsResult = await adapter.GetLabsAsync(serverId);
                if (labsResult.Labs == null)
                {
                    return View(new List<LabDTO>());
                }
                ViewBag.ServerId = serverId;
                ViewBag.ServerName = server.Name;
                ViewBag.PlatformName = adapter.PlatformName.ToString();
                return View(labsResult.Labs);
            }
            catch (Exception ex)
            {
                _logger.LogError($"PlatformController.LabList failed for serverId {serverId}: {ex}");
                TempData["ErrorMessage"] = _localizer["AnErrorOccured"].Value;
                return RedirectToAction("Index", "Home");
            }
        }


        /// <summary>
        /// Displays detailed information about a specific lab on the selected server.
        /// </summary>
        /// <remarks>Redirects to the login page if the user is not authenticated. If the server or lab is
        /// not found, or if authentication fails, the user is redirected with an error message. Only supported platform
        /// types are processed.</remarks>
        /// <param name="serverId">The unique identifier of the server hosting the lab.</param>
        /// <param name="labId">The unique identifier of the lab to display information for.</param>
        /// <returns>A view displaying the lab details if found and accessible; otherwise, a redirect to an appropriate page with
        /// an error message.</returns>
        public async Task<IActionResult> LabInfo(int serverId, string labId)
        {
            if (User.Identity != null && !User.Identity.IsAuthenticated)
            {
                return RedirectToAction("Index", "Login");
            }

            var server = _serverService.GetServerById(serverId);
            if (server == null)
            {
                TempData["ErrorMessage"] = _localizer["ServerNotFound"].Value;
                return RedirectToAction("Index", "Home");
            }
            var online = await _serverService.IsServerOnlineAsync(server.IpAddress);
            if(!online)
            {
                TempData["ErrorMessage"] = _localizer["ServerOffline"].Value;
                return RedirectToAction("Index", "Home");
            }

            try
            {
                if (server.Platform == PlatformType.Unknown)
                {
                    TempData["ErrorMessage"] = _localizer["UnsupportedPlatform"].Value;
                    return RedirectToAction("Index", "Home");
                }
                IVirtualizationAdapter adapter = _platformManager.GetAdapter(server.Platform);
                
                var response = await adapter.AuthenticateAsync(server.Id);
                if (!response.Valid)
                {
                    TempData["ErrorMessage"] = $"{_localizer["AuthFailed"].Value} {response.Message}";
                    return RedirectToAction("Index", "Home");
                }

                var labInfoResult = await adapter.GetLabInfoAsync(serverId,labId);
                if (labInfoResult.Lab == null)
                {
                    TempData["ErrorMessage"] = $"{_localizer["LabWithIDNotFound"].Value} (ID: {labId})";
                    return RedirectToAction("LabList", "Platform", new { serverId = serverId });
                }

                if (labInfoResult.Lab.Topology == null)
                {
                    try
                    {
                        labInfoResult.Lab.Topology = await adapter.GetLabTopologyAsync(serverId, labId);
                    }
                    catch (Exception topoEx)
                    {
                        _logger.LogWarning($"PlatformController.LabInfo - Failed to load topology preview for serverId {serverId}, labId {labId}: {topoEx.Message}");
                    }
                }
                int currentUserId = _userService.GetUserId(User.Identity.Name);
                var owned = _userLabOwnership.IsLabAlreadyOwned(currentUserId, serverId, labId);

                bool mainOwner = false;
                List<string> owners = new List<string>();
                var ownersList = _userLabOwnership.GetAllUserLabsByServerAndLabId(serverId, labId);

                if (ownersList != null && ownersList.Count > 0)
                {
                    mainOwner = ownersList.First().UserId == currentUserId;
                    owners = (from item in ownersList
                        select _userService.GetUsername(item.UserId)).ToList();
                }

                bool hasActiveReservation = HasActiveReservationForLab(serverId, labId, currentUserId);

                ViewBag.MainOwner = mainOwner;
                ViewBag.Owners = owners;
                ViewBag.ServerId = serverId;
                ViewBag.ServerName = server.Name;
                ViewBag.PlatformName = adapter.PlatformName.ToString();
                ViewBag.Owned = owned.owned;
                ViewBag.UserOwn = owned.userOwns;
                ViewBag.HasActiveReservation = hasActiveReservation;
                return View(labInfoResult.Lab);
            }
            catch (Exception ex)
            {
                _logger.LogError($"PlatformController.LabInfo failed for serverId {serverId}, labId {labId}: {ex}");
                TempData["ErrorMessage"] = _localizer["AnErrorOccured"].Value;
                return RedirectToAction("Index", "Home");
            }
        }

        /// <summary>
        /// Adds a collaborator to a specified lab on a given server.
        /// </summary>
        /// <remarks>The method requires the user to be authenticated. If the server, lab, or user is not
        /// found, or if the platform is unsupported, an error message is set and the user is redirected accordingly.
        /// Success and error messages are provided via TempData for display in the UI.</remarks>
        /// <param name="serverId">The unique identifier of the server where the lab is hosted.</param>
        /// <param name="labId">The unique identifier of the lab to which the collaborator will be added.</param>
        /// <param name="collaboratorUsername">The username of the user to be added as a collaborator.</param>
        /// <returns>A task that represents the asynchronous operation. The task result contains an IActionResult that redirects
        /// to the appropriate view based on the outcome of the operation.</returns>
        [HttpPost]
        public async Task<IActionResult> AddCollaborator(int serverId, string labId, string collaboratorUsername)
        {
            if (User.Identity != null && !User.Identity.IsAuthenticated)
                return RedirectToAction("Index", "Login");

            // SECURITY: only admin or the main owner of the lab can add collaborators
            int currentUserId = _userService.GetUserId(User.Identity?.Name ?? string.Empty);
            if (!User.IsInRole("Admin") && !_userLabOwnership.IsMainOwner(currentUserId, serverId, labId))
            {
                TempData["ErrorMessage"] = _localizer["AccessDenied"].Value;
                return RedirectToAction("LabInfo", "Platform", new { serverId = serverId, labId = labId });
            }

            try
            {
                var server = _serverService.GetServerById(serverId);
                if (server == null)
                {
                    TempData["ErrorMessage"] = _localizer["ServerNotFound"].Value;
                    return RedirectToAction("Index", "Home");
                }

                if (server.Platform == PlatformType.Unknown)
                {
                    TempData["ErrorMessage"] = _localizer["UnsupportedPlatform"].Value;
                    return RedirectToAction("Index", "Home");
                }

                int collaboratorId = _userService.GetUserId(collaboratorUsername);
                if (collaboratorId == -1)
                {
                    TempData["ErrorMessage"] = _localizer["UserNotFound"].Value;
                    return RedirectToAction("LabInfo", "Platform", new { serverId = serverId, labId = labId });
                }

                var ownershipRecord = new BusinessLayer.Models.UserLabOwnershipModel
                {
                    UserId = collaboratorId,
                    LabId = labId,
                    ServerId = serverId
                };


                var result = _userLabOwnership.InsertUserLabOwnership(ownershipRecord);

                if (result.Item1)
                {
                    TempData["SuccessMessage"] = $"{_localizer["UserCollaboratorAdded"].Value} : {collaboratorUsername}";
                }
                else
                {
                    TempData["ErrorMessage"] = result.Item2;
                }
            }
            catch (Exception ex) {
                _logger.LogError($"PlatformController.AddCollaborator failed for serverId {serverId}, labId {labId}, collaborator {collaboratorUsername}: {ex}");
                TempData["ErrorMessage"] = _localizer["AnErrorOccured"].Value;
            }
            return RedirectToAction("LabInfo","Platform", new { serverId = serverId ,labId = labId});
        }

        /// <summary>
        /// Imports a lab configuration file.
        /// </summary>
        /// <param name="file"> File containing lab to be imported (YAML(CML)/ZIP(EVE)) </param>
        /// <param name="serverId"> ID of the server where to import </param>
        /// <returns> An <see cref="Task{IActionResult}"/> that renders LabList and gives a message about success or failure </returns>
        [HttpPost]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> ImportLab(IFormFile file, int serverId)
        {
            if (User.Identity != null && !User.Identity.IsAuthenticated)
                return RedirectToAction("Index", "Login");
            if (file == null)
            {
                TempData["ErrorMessage"] =_localizer["FileNotFound"].Value;
                return RedirectToAction("LabList", "Platform", new { serverId = serverId });
            }
            var server = _serverService.GetServerById(serverId);
            if (server == null)
            {
                TempData["ErrorMessage"] = _localizer["ServerNotFound"].Value;
                return RedirectToAction("Index", "Home");
            }
            var online = await _serverService.IsServerOnlineAsync(server.IpAddress);
            if(!online)
            {
                TempData["ErrorMessage"] = _localizer["ServerOffline"].Value;
                return RedirectToAction("Index", "Home");
            }
            if (server.Platform == PlatformType.Unknown)
            {
                TempData["ErrorMessage"] = _localizer["UnsupportedPlatform"].Value;
                return RedirectToAction("Index", "Home");
            }
            IVirtualizationAdapter adapter = _platformManager.GetAdapter(server.Platform);
            var res = await adapter.ImportLab(serverId, file);
            if (res)
            {
                TempData["SuccessMessage"] = _localizer["LabImportSuccess"].Value;
                return RedirectToAction("LabList", "Platform", new { serverId = serverId });
            }
            TempData["ErrorMessage"] = _localizer["AnErrorOccured"].Value;
            return RedirectToAction("LabList", "Platform", new { serverId = serverId });

        }

        /// <summary>
        /// Asynchronously downloads a virtualization lab topology or export file from the specified server.
        /// The file format (e.g., .yaml for CML, .zip for EVE-NG) is automatically determined by the underlying platform adapter.
        /// </summary>
        /// <param name="serverId">The unique identifier of the target server where the lab is hosted.</param>
        /// <param name="labId">The unique identifier of the specific lab to be downloaded.</param>
        /// <param name="labDto">An optional data transfer object containing lab metadata, typically used to generate a safe and descriptive filename for the download.</param>
        /// <returns>
        /// A file download response (<see cref="FileContentResult"/>) containing the lab data upon success, 
        /// or a redirection to the lab list view with an error message if the download fails or the server is not found.
        /// </returns>
        public async Task<IActionResult> DownloadLab(int serverId, string? labId, LabDTO? labDto)
        {
            if (User.Identity != null && !User.Identity.IsAuthenticated)
                return RedirectToAction("Index", "Login");
            var server = _serverService.GetServerById(serverId);
            if (server == null)
            {
                TempData["ErrorMessage"] = _localizer["ServerNotFound"].Value;
                return RedirectToAction("Index", "Home");
            }
            var online = await _serverService.IsServerOnlineAsync(server.IpAddress);
            if(!online)
            {
                TempData["ErrorMessage"] = _localizer["ServerOffline"].Value;
                return RedirectToAction("Index", "Home");
            }
            if (server.Platform == PlatformType.Unknown)
            {
                TempData["ErrorMessage"] = _localizer["UnsupportedPlatform"].Value;
                return RedirectToAction("Index", "Home");
            }
            if (labId == null)
            {
                return RedirectToAction("Index", "Home");
            }
            IVirtualizationAdapter adapter = _platformManager.GetAdapter(server.Platform);
            ViewBag.ServerID = serverId;
            if (labDto == null || string.IsNullOrEmpty(labDto.Id))
            {
                var labResult = await adapter.GetLabInfoAsync(serverId, labId);
                labDto = labResult.Lab;
            }
            var data = await adapter.DownloadLab(serverId, labId, labDto);
            if (data.FileContent == null)
            {
                TempData["ErrorMessage"] = data.Message;
                return RedirectToAction("LabList", "Platform", new { serverId = serverId });
            }
            return File(data.FileContent, data.ContentType, data.FileName);
        }

        /// <summary>
        /// Deletes a lab identified by the specified server and lab identifiers and redirects to the lab list view.
        /// </summary>
        /// <remarks>If the user is not authenticated, the method redirects to the login page. If the
        /// server is not found or the platform type is unsupported, an error message is displayed and the user is
        /// redirected to the home page. Success or error messages are set in TempData based on the result of the
        /// deletion.</remarks>
        /// <param name="serverId">The unique identifier of the server that hosts the lab to be deleted.</param>
        /// <param name="labId">The unique identifier of the lab to delete.</param>
        /// <returns>A task that represents the asynchronous operation. The task result contains an <see cref="IActionResult"/>
        /// that redirects the user to the appropriate view based on the outcome of the deletion.</returns>
        [HttpPost]
        public async Task<IActionResult> DeleteLab(int serverId, string labId)
        {
            if (User.Identity == null || !User.Identity.IsAuthenticated)
                return RedirectToAction("Index", "Login");

            if (!User.IsInRole("Admin"))
            {
                TempData["ErrorMessage"] = _localizer["AccessDenied"].Value;
                string referer = Request.Headers.Referer.ToString();
                if (!string.IsNullOrEmpty(referer) && Uri.TryCreate(referer, UriKind.Absolute, out var uri) && uri.Host == Request.Host.Host)
                {
                    return Redirect(referer);
                }
                return RedirectToAction("LabInfo", "Platform", new { serverId = serverId, labId = labId });
            }

            var server = _serverService.GetServerById(serverId);
            if (server == null)
            {
                TempData["ErrorMessage"] = _localizer["ServerNotFound"].Value;
                return RedirectToAction("Index", "Home");
            }
            var online = await _serverService.IsServerOnlineAsync(server.IpAddress);
            if(!online)
            {
                TempData["ErrorMessage"] = _localizer["ServerOffline"].Value;
                return RedirectToAction("Index", "Home");
            }
            if (server.Platform == PlatformType.Unknown)
            {
                TempData["ErrorMessage"] = _localizer["UnsupportedPlatform"].Value;
                return RedirectToAction("Index", "Home");
            }

            IVirtualizationAdapter adapter = _platformManager.GetAdapter(server.Platform);
            var result = await adapter.DeleteLab(serverId, labId);
            if (result.value)
            {
                // Clean up ownership records and reservations for the deleted lab
                _userLabOwnership.DeleteAllOwnershipsForLab(serverId, labId);
                var reservations = _reservationService.GetReservationsByServerId(serverId);
                if (reservations != null)
                {
                    foreach (var res in reservations.Where(r => r.LabId == labId))
                    {
                        _reservationService.DeleteReservation(res.Id);
                    }
                }
                TempData["SuccessMessage"] = _localizer["LabDeleteSuccess"].Value;
            }
            else
            {
                TempData["ErrorMessage"] = result.message ?? _localizer["LabDeleteError"].Value;
            }
            return RedirectToAction("LabList", "Platform", new { serverId = serverId });
        }

        /// <summary>
        /// Starts the specified lab on the given server and redirects to the lab information page or an appropriate
        /// error page.
        /// </summary>
        /// <remarks>If the user is not authenticated, the method redirects to the login page. If the
        /// server is not found or the platform type is unsupported, the method redirects to the home page with an error
        /// message. Success and error messages are set using TempData for display on the redirected page.</remarks>
        /// <param name="serverId">The unique identifier of the server on which to start the lab.</param>
        /// <param name="labId">The identifier of the lab to be started.</param>
        /// <returns>A task that represents the asynchronous operation. The task result contains an IActionResult that redirects
        /// to the lab information page if the operation succeeds, or to an error page if the operation fails.</returns>
        [HttpPost]
        public async Task<IActionResult> StartLab(int serverId, string labId)
        {
            if (User.Identity == null || !User.Identity.IsAuthenticated)
                return RedirectToAction("Index", "Login");
            var server = _serverService.GetServerById(serverId);
            if (server == null)
            {
                TempData["ErrorMessage"] = _localizer["ServerNotFound"].Value;
                return RedirectToAction("Index", "Home");
            }
            var online = await _serverService.IsServerOnlineAsync(server.IpAddress);
            if(!online)
            {
                TempData["ErrorMessage"] = _localizer["ServerOffline"].Value;
                return RedirectToAction("Index", "Home");
            }
            if (server.Platform == PlatformType.Unknown)
            {
                TempData["ErrorMessage"] = _localizer["UnsupportedPlatform"].Value;
                return RedirectToAction("Index", "Home");
            }

            bool isAdmin = User.IsInRole("Admin");

            // For non-admin users, enforce ownership and active reservation requirements.
            // Admin can start any lab at any time, even without an active reservation and regardless of owners.
            if (!isAdmin)
            {
                // SECURITY CHECK: Ownership
                int currentUserId = _userService.GetUserId(User.Identity.Name);
                var ownership = _userLabOwnership.IsLabAlreadyOwned(currentUserId, serverId, labId);
                if (!ownership.userOwns && !HasActiveReservationForLab(serverId, labId, currentUserId))
                {
                    TempData["ErrorMessage"] = _localizer["AccessDenied"].Value ?? "Access Denied: You are not authorized for this lab.";
                    return RedirectToAction("LabInfo", "Platform", new { serverId = serverId, labId = labId });
                }

                // SECURITY CHECK: Active Reservation
                var reservations = _reservationService.GetReservationsByServerId(serverId);
                if (reservations != null)
                {
                    var now = DateTime.Now;
                    var activeReservation = reservations.FirstOrDefault(r => r.ReservationStart <= now && r.ReservationEnd >= now);
                    
                    if (activeReservation != null)
                    {
                        if (activeReservation.LabId != labId || (!ownership.userOwns && activeReservation.UserId != currentUserId))
                        {
                            TempData["ErrorMessage"] = _localizer["ServerReservedByAnother"].Value ?? "The server is currently reserved for another lab or by another user.";
                            return RedirectToAction("LabInfo", "Platform", new { serverId = serverId, labId = labId });
                        }
                    }
                    else
                    {
                        // Strict reservation policy: Cannot start without an active reservation right now.
                        TempData["ErrorMessage"] = _localizer["NoActiveReservation"].Value ?? "You must have an active reservation to start a lab.";
                        return RedirectToAction("LabInfo", "Platform", new { serverId = serverId, labId = labId });
                    }
                }
            }

            IVirtualizationAdapter adapter = _platformManager.GetAdapter(server.Platform);
            var result = await adapter.StartLabAsync(serverId, labId);
            if (result.value)
            {
                TempData["SuccessMessage"] = _localizer["LabStartedSuccess"].Value;
            }
            else
            {
                TempData["ErrorMessage"] = result.message ?? _localizer["LabStartError"].Value;
            }
            return RedirectToAction("LabInfo", "Platform", new { serverId = serverId, labId = labId });
        }

        /// <summary>
        /// Stops the specified lab on the given server and redirects to the lab information page with a status message.
        /// </summary>
        /// <remarks>If the user is not authenticated, the method redirects to the login page. If the
        /// server is not found or the platform type is unsupported, the user is redirected to the home page with an
        /// error message. The result of the stop operation is communicated to the user via a status message.</remarks>
        /// <param name="serverId">The unique identifier of the server hosting the lab to be stopped.</param>
        /// <param name="labId">The identifier of the lab to stop on the specified server.</param>
        /// <returns>A task that represents the asynchronous operation. The task result contains an <see cref="IActionResult"/>
        /// that redirects to the lab information page with a success or error message.</returns>
        [HttpPost]
        public async Task<IActionResult> StopLab(int serverId, string labId)
        {
            if (User.Identity == null || !User.Identity.IsAuthenticated)
                return RedirectToAction("Index", "Login");
            var server = _serverService.GetServerById(serverId);
            if (server == null)
            {
                TempData["ErrorMessage"] = _localizer["ServerNotFound"].Value;
                return RedirectToAction("Index", "Home");
            }
            var online = await _serverService.IsServerOnlineAsync(server.IpAddress);
            if(!online)
            {
                TempData["ErrorMessage"] = _localizer["ServerOffline"].Value;
                return RedirectToAction("Index", "Home");
            }
            if (server.Platform == PlatformType.Unknown)
            {
                TempData["ErrorMessage"] = _localizer["UnsupportedPlatform"].Value;
                return RedirectToAction("Index", "Home");
            }

            // SECURITY CHECK: Ownership & Active reservation (Admin can stop any lab at any time)
            if (!User.IsInRole("Admin"))
            {
                int currentUserId = _userService.GetUserId(User.Identity.Name);
                var ownership = _userLabOwnership.IsLabAlreadyOwned(currentUserId, serverId, labId);
                if (!ownership.userOwns && !HasActiveReservationForLab(serverId, labId, currentUserId))
                {
                    TempData["ErrorMessage"] = _localizer["AccessDenied"].Value ?? "Access Denied: You are not authorized for this lab.";
                    return RedirectToAction("LabInfo", "Platform", new { serverId = serverId, labId = labId });
                }
            }

            IVirtualizationAdapter adapter = _platformManager.GetAdapter(server.Platform);
            var result = await adapter.StopLabAsync(serverId, labId);
            if (result.value)
            {
                TempData["SuccessMessage"] = _localizer["LabStoppedSuccess"].Value;
            }
            else
            {
                TempData["ErrorMessage"] = result.message ?? _localizer["LabStopError"].Value;
            }
            return RedirectToAction("LabInfo", "Platform", new { serverId = serverId, labId = labId });
        }

        /// <summary>
        /// Retrieves and displays the list of nodes for a specified lab on a given server.
        /// </summary>
        /// <remarks>Redirects to the login page if the user is not authenticated. If the server is not
        /// found or the platform is unsupported, the user is redirected to the home page with an error message. If node
        /// retrieval fails, the user is redirected to the lab information page with an error message.</remarks>
        /// <param name="serverId">The unique identifier of the server hosting the lab. Must correspond to an existing server.</param>
        /// <param name="labId">The identifier of the lab whose nodes are to be listed. Cannot be null.</param>
        /// <returns>A task that represents the asynchronous operation. The task result contains an IActionResult that renders
        /// the node list view if successful, or redirects to an appropriate page with an error message if the operation
        /// fails or the user is not authenticated.</returns>
        public async Task<IActionResult> LabNodeList(int serverId, string labId)
        {
            if (User.Identity != null && !User.Identity.IsAuthenticated)
                return RedirectToAction("Index", "Login");
            var server = _serverService.GetServerById(serverId);
            if (server == null)
            {
                TempData["ErrorMessage"] = _localizer["ServerNotFound"].Value;
                return RedirectToAction("Index", "Home");
            }
            var online = await _serverService.IsServerOnlineAsync(server.IpAddress);
            if(!online)
            {
                TempData["ErrorMessage"] = _localizer["ServerOffline"].Value;
                return RedirectToAction("Index", "Home");
            }
            if (server.Platform == PlatformType.Unknown)
            {
                TempData["ErrorMessage"] = _localizer["UnsupportedPlatform"].Value;
                return RedirectToAction("Index", "Home");
            }
            IVirtualizationAdapter adapter = _platformManager.GetAdapter(server.Platform);
            var result = await adapter.GetAllNodes(serverId, labId);
            if (result.Nodes == null)
            {
                TempData["ErrorMessage"] = result.Message ?? _localizer["LabNodesError"].Value;
                return RedirectToAction("LabInfo", "Platform", new { serverId = serverId, labId = labId });
            }

            ViewBag.ServerId = serverId;
            ViewBag.LabId = labId;
            ViewBag.ServerName = server.Name;
            ViewBag.PlatformName = server.Platform.ToString();
            ViewBag.CanAccessConsole = CanUserAccessLabConsole(serverId, labId);

            return View(result.Nodes);
        }

        /// <summary>
        /// Vykreslí samostatné plovoucí okno prohlížeče s webovým terminálem (<c>xterm.js</c>) pro vybraný síťový prvek.
        /// Umožňuje uživateli otevřít více konzolí různých prvků (např. Router1 a Switch1) současně vedle sebe.
        /// </summary>
        /// <param name="serverId">Unikátní identifikátor virtualizačního serveru.</param>
        /// <param name="labId">Identifikátor laboratoře na virtualizačním serveru.</param>
        /// <param name="nodeId">Identifikátor cílového prvku v laboratoři (např. <c>n0</c>).</param>
        /// <param name="nodeName">Zobrazovaný název prvku (např. <c>Router1</c>) pro titulek okna.</param>
        /// <returns>Pohled <c>NodeConsole.cshtml</c> při platném oprávnění, jinak přesměrování s chybovou hláškou.</returns>
        [HttpGet]
        public IActionResult NodeConsole(int serverId, string labId, string nodeId, string? nodeName = null)
        {
            if (User.Identity == null || !User.Identity.IsAuthenticated)
                return RedirectToAction("Index", "Login");

            if (!CanUserAccessLabConsole(serverId, labId))
            {
                TempData["ErrorMessage"] = _localizer["AccessDenied"].Value ?? "Access Denied.";
                return RedirectToAction("LabInfo", "Platform", new { serverId = serverId, labId = labId });
            }

            var server = _serverService.GetServerById(serverId);
            if (server == null)
            {
                TempData["ErrorMessage"] = _localizer["ServerNotFound"].Value;
                return RedirectToAction("Index", "Home");
            }

            ViewBag.ServerId = serverId;
            ViewBag.LabId = labId;
            ViewBag.NodeId = nodeId;
            ViewBag.NodeName = string.IsNullOrWhiteSpace(nodeName) ? nodeId : nodeName;
            ViewBag.ServerName = server.Name;
            ViewBag.PlatformName = server.Platform.ToString();

            return View();
        }

        /// <summary>
        /// WebSocket koncový bod (Endpoint), který přijímá spojení z klientského terminálu <c>xterm.js</c>,
        /// ověří oprávnění přihlášeného uživatele k dané laboratoři a předá řízení třídě <see cref="NodeConsoleProxy"/>
        /// pro obousměrný přenos CLI komunikace mezi prohlížečem a virtualizačním serverem (Cisco CML / EVE-NG).
        /// </summary>
        /// <param name="serverId">ID virtualizačního serveru v databázi.</param>
        /// <param name="labId">ID laboratoře na virtualizačním serveru.</param>
        /// <param name="nodeId">ID konkrétního síťového prvku (uzlu).</param>
        /// <param name="line">Číslo sériové linky prvku (výchozí 0).</param>
        /// <param name="cols">Počet sloupců terminálu v prohlížeči (pro nastavení PTY).</param>
        /// <param name="rows">Počet řádků terminálu v prohlížeči (pro nastavení PTY).</param>
        [IgnoreAntiforgeryToken]
        public async Task ConsoleWs(int serverId, string labId, string nodeId, int line = 0, int cols = 120, int rows = 32)
        {
            if (!HttpContext.WebSockets.IsWebSocketRequest)
            {
                HttpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            // Bezpečnostní kontrola: Uživatel musí být přihlášen a mít oprávnění k manipulaci s danou laboratoří
            if (User.Identity == null || !User.Identity.IsAuthenticated || !CanUserAccessLabConsole(serverId, labId))
            {
                HttpContext.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }

            var server = _serverService.GetServerById(serverId);
            if (server == null || server.Platform == PlatformType.Unknown)
            {
                HttpContext.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            uint safeCols = cols >= 20 && cols <= 500 ? (uint)cols : 120;
            uint safeRows = rows >= 10 && rows <= 200 ? (uint)rows : 32;

            IVirtualizationAdapter adapter = _platformManager.GetAdapter(server.Platform);
            using var webSocket = await HttpContext.WebSockets.AcceptWebSocketAsync();
            await NodeConsoleProxy.HandleConsoleSessionAsync(
                webSocket,
                User.Identity.Name ?? string.Empty,
                server,
                labId,
                nodeId,
                line,
                safeCols,
                safeRows,
                adapter,
                HttpContext.RequestAborted);
        }

        /// <summary>
        /// Ověří, zda má aktuálně přihlášený uživatel oprávnění otevřít sériovou konzoli prvku v dané laboratoři.
        /// Přístup je povolen administrátorovi, vlastníkovi/spoluvlastníkovi laboratoře nebo uživateli s právě aktivní rezervací.
        /// </summary>
        /// <param name="serverId">ID serveru, na němž laboratoř běží.</param>
        /// <param name="labId">ID laboratoře.</param>
        /// <returns><see langword="true"/>, pokud má uživatel oprávnění ke konzoli; jinak <see langword="false"/>.</returns>
        private bool CanUserAccessLabConsole(int serverId, string labId)
        {
            if (User.Identity == null || !User.Identity.IsAuthenticated)
                return false;
            if (User.IsInRole("Admin"))
                return true;

            int currentUserId = _userService.GetUserId(User.Identity.Name ?? string.Empty);
            if (currentUserId < 0)
                return false;

            var ownership = _userLabOwnership.IsLabAlreadyOwned(currentUserId, serverId, labId);
            return ownership.userOwns || HasActiveReservationForLab(serverId, labId, currentUserId);
        }

        /// <summary>
        /// Returns true when the user has a reservation for this lab that is active right now.
        /// </summary>
        private bool HasActiveReservationForLab(int serverId, string labId, int userId)
        {
            var now = DateTime.Now;
            var reservations = _reservationService.GetReservationsByServerId(serverId);
            return reservations != null && reservations.Any(r =>
                r.UserId == userId && r.LabId == labId && r.ReservationStart <= now && r.ReservationEnd >= now);
        }

        /// <summary>
        /// Checks the online status of the specified server and returns the result as a JSON response.
        /// </summary>
        /// <param name="serverId">The unique identifier of the server to check. Must correspond to an existing server.</param>
        /// <returns>A JSON result containing an 'isOnline' property set to <see langword="true"/> if the server is online;
        /// otherwise, <see langword="false"/>.</returns>
        [HttpGet]
        public async Task<IActionResult> CheckServerStatus(int serverId)
        {
            var server = _serverService.GetServerById(serverId);
            if (server == null) return Json(new { isOnline = false });

            bool online = await _serverService.IsServerOnlineAsync(server.IpAddress);

            return Json(new { isOnline = online });
        }
    }
}

