using AutoCall.Common.Enums;
using AutoDispatch.Data;
using AutoCall.WPF.Helpers;
using AutoDispatch.Dtos.Enums;
using AutoDispatch.Logic.ViewModels;
using System.Linq;

namespace AutoCall.WPF.UserControls.Boards {
    public class DispatchCommands {

        private DispatchActions da;
        private IDispatchControl dc;

        #region [ Commands ]

        public Command CreateLoadCommand { get; set; }
        public Command GenerateLoadCommand { get; set; }

        public Command CarrierDispatchAtPickUpCommand { get; set; }
        public Command CarrierDispatchPickedUpCommand { get; set; }
        public Command CarrierDispatchInTransitCommand { get; set; }
        public Command CarrierDispatchMoveToDestinationWarehouseCommand { get; set; }
        public Command CarrierDispatchAtDeliveryCommand { get; set; }
        public Command CarrierDispatchDeliveredCommand { get; set; }

        public Command BrokerDispatchAtPickUpCommand { get; set; }
        public Command BrokerDispatchPickedUpCommand { get; set; }
        public Command BrokerDispatchDeliveredCommand { get; set; }

        public Command ViewTrailerCommand { get; set; }
        public Command ViewCarrierCommand { get; set; }

        public Command SetDestinationWarehouseCommand { get; set; }
        public Command MoveToWarehouseCommand { get; set; }
        public Command MoveToYardCommand { get; set; }
        public Command MoveToTrailerCommand { get; set; }
        public Command MoveToAccountingCommand { get; set; }
        public Command MoveToAccountingAsDeliveredCommand { get; set; }
        public Command MoveToAccountingTNUCommand { get; set; }

        public Command EditLoadCommand { get; set; }
        public Command EditCarrierCommand { get; set; }
        public Command EditDatDriverCommand { get; set; }
        public Command EditComments1Command { get; set; }
        public Command EditComments2Command { get; set; }
        public Command EditConsolidationCommand { get; set; }
        public Command EditExpensesCommand { get; set; }
        public Command EditGainsCommand { get; set; }
        public Command EditConfirmationCommand { get; set; }
        public Command EditLineHaulCommand { get; set; }
        public Command EditInvoiceCommand { get; set; }

        public Command ChangeLocationCommand { get; set; }

        public Command ViewHistoryLocationsCommand { get; set; }
        public Command ViewHistoryChangesCommand { get; set; }
        public Command CopySummaryCommand { get; set; }
        public Command ShowTripCommand { get; set; }
        public Command ShowRatesCommand { get; set; }
        public Command PreviewImagesCommand { get; set; }

        public Command UnassignCommand { get; set; }
        public Command UndoCommand { get; set; }

        public Command DeleteLoadCommand { get; set; }
        public Command DeleteConfirmationCommand { get; set; }
        public Command DeleteBOLCommand { get; set; }
        public Command DeletePODCommand { get; set; }
        public Command DeletePhotoCommand { get; set; }

        public Command CreateInvoiceCommand { get; set; }
        public Command CreateConfirmationCommand { get; set; }
        public Command CreateBOLCommand { get; set; }
        public Command IssuesCommand { get; set; }
        public Command BondCommand { get; set; }

        public Command SendConfirmationCommand { get; set; }
        public Command SendInvoiceCommand { get; set; }

        public Command ResendConfirmationCommand { get; set; }
        public Command ResendInvoiceCommand { get; set; }

        public Command AssignDriverCommand { get; set; }
        public Command AssignTrailerCommand { get; set; }
        public Command AssignCarrierCommand { get; set; }
        public Command AssignBrokerLoadCommand { get; set; }

        public Command AttachConfirmationCommand { get; set; }
        public Command AttachPhotoCommand { get; set; }
        public Command AttachBOLCommand { get; set; }
        public Command AttachPODCommand { get; set; }
        public Command AttachInvoiceCommand { get; set; }
        public Command AttachCheckCommand { get; set; }

        public Command PaidCommand { get; set; }
        public Command UnpaidCommand { get; set; }
        public Command OpenPhotoCommand { get; set; }
        public Command OpenCheckCommand { get; private set; }
        public Command OpenConfirmationCommand { get; set; }
        public Command OpenBOLCommand { get; set; }
        public Command OpenPODCommand { get; set; }
        public Command OpenInvoiceCommand { get; set; }
        public Command OpenWebSetupPacketCommand { get; set; }
        public Command OpenTrailerSchemeCommand { get; set; }
        public Command OpenPaperworkCommand { get; set; }

        public Command OpenTrailerCommand { get; set; }

        public Command EnableCarrierViewTrackerCommand { get; set; }
        public Command DisableCarrierViewTrackerCommand { get; set; }
        public Command SyncCarrierViewTrackerCommand { get; set; }

        public Command GoToLinkedWrapperCommand { get; set; }
        public Command ParseBrokerConfirmationCommand { get; set; }
        public Command ParseCarrierConfirmationCommand { get; set; }

        #endregion [ Commands ]

        #region [ .ctor ]

        public DispatchCommands(DispatchActions dispatchActions, IDispatchControl dispatchControl) {

            da = dispatchActions;
            dc = dispatchControl;

            var myRole = (RoleName)UserSession.Current.Roles;

            this.ViewTrailerCommand = new Command(nameof(ViewTrailerCommand), this.dc?.DispatchBoardType, myRole, RoleName.Agent,
                w => this.da.ViewTrailerAction(w));
            this.ViewCarrierCommand = new Command(nameof(ViewCarrierCommand), this.dc?.DispatchBoardType, myRole, RoleName.Agent,
                w => this.da.ViewCarrierAction(w));
            this.CreateLoadCommand = new Command(nameof(CreateLoadCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher,
                w => this.da.CreateLoadAction(), extraRoles: new[] { RoleName.Agent });
            this.GenerateLoadCommand = new Command(nameof(GenerateLoadCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher,
                w => this.da.GenerateLoadAction(), extraRoles: new[] { RoleName.Agent });

            this.CarrierDispatchAtPickUpCommand = new Command(nameof(CarrierDispatchAtPickUpCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher,
                w => this.da.CarrierDispatchAtPickUpAction(w),
                w => w.Load.ShipmentId == null && w.Load.ContainerType == ContainerType.None && 
                    (w.Load.Status == LoadStatus.Assigned || w.Load.Status == LoadStatus.Waiting1));
            this.CarrierDispatchPickedUpCommand = new Command(nameof(CarrierDispatchPickedUpCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher,
                w => this.da.CarrierDispatchPickedUpAction(w),
                w => w.Load.ShipmentId == null && w.Load.ContainerType == ContainerType.None && w.Load.Status == LoadStatus.AtPickUp);
            this.CarrierDispatchInTransitCommand = new Command(nameof(CarrierDispatchInTransitCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher,
                w => this.da.CarrierDispatchInTransitAction(w),
                w => w.Load.ShipmentId == null && w.Load.ContainerType == ContainerType.None && w.Load.Status == LoadStatus.PickedUp);
            this.CarrierDispatchMoveToDestinationWarehouseCommand = new Command(nameof(CarrierDispatchMoveToDestinationWarehouseCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher,
                w => this.da.CarrierDispatchMoveToDestinationWarehouseAction(w),
                w => w.Load.ShipmentId == null &&
                    (w.Load.Status == LoadStatus.InTransit || w.Load.Status == LoadStatus.Waiting2) &&
                    (w.Load.DestinationWarehouseId != null && w.Load.WarehouseId == null));
            this.CarrierDispatchAtDeliveryCommand = new Command(nameof(CarrierDispatchAtDeliveryCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher,
                w => this.da.CarrierDispatchAtDeliveryAction(w),
                w => w.Load.ShipmentId == null && 
                    (w.Load.Status == LoadStatus.InTransit || w.Load.Status == LoadStatus.Waiting2) &&
                    (w.Load.DestinationWarehouseId == null || w.Load.DestinationWarehouseId == w.Load.WarehouseId));
            this.CarrierDispatchDeliveredCommand = new Command(nameof(CarrierDispatchDeliveredCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher,
                w => this.da.CarrierDispatchDeliveredAction(w),
                w => w.Load.ShipmentId == null && 
                    (w.Load.Status == LoadStatus.AtDelivery || w.Load.Status == LoadStatus.Waiting2) &&
                    (w.Load.DestinationWarehouseId == null || w.Load.DestinationWarehouseId == w.Load.WarehouseId));
            this.BrokerDispatchAtPickUpCommand = new Command(nameof(BrokerDispatchAtPickUpCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher,
                w => this.da.BrokerDispatchAtPickUpAction(w),
                w => w.Load.BOLFileView != null &&
                     w.Load.Status == LoadStatus.Assigned || w.Load.Status == LoadStatus.Waiting1,
                extraRoles: new[] { RoleName.Agent });
            this.BrokerDispatchPickedUpCommand = new Command(nameof(BrokerDispatchPickedUpCommand), this.dc?.DispatchBoardType, myRole, RoleName.Warehouse,
                w => this.da.BrokerDispatchPickedUpAction(w),
                w => w.Load.BOLFileView != null &&
                     w.Load.Status == LoadStatus.AtPickUp,
                extraRoles: new[] { RoleName.Agent });
            this.BrokerDispatchDeliveredCommand = new Command(nameof(BrokerDispatchDeliveredCommand), this.dc?.DispatchBoardType, myRole, RoleName.Warehouse,
                w => this.da.BrokerDispatchDeliveredAction(w),
                w => w.Load.Status == LoadStatus.InTransit || w.Load.Status == LoadStatus.AtDelivery || w.Load.Status == LoadStatus.Waiting2,
                extraRoles: new[] { RoleName.Agent });

            this.AssignCarrierCommand = new Command(nameof(AssignCarrierCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.AssignCarrierAction,
                w => w.Load.ParentId == null, extraRoles: new[] { RoleName.Agent });
            this.AssignDriverCommand = new Command(nameof(AssignDriverCommand), this.dc?.DispatchBoardType, myRole, RoleName.Warehouse, this.da.AssignDriverAction,
                w => w.Load.ContainerType == ContainerType.None || w.Load.ContainerType == ContainerType.Quantity);
            this.AssignTrailerCommand = new Command(nameof(AssignTrailerCommand), this.dc?.DispatchBoardType, myRole, RoleName.Warehouse, this.da.AssignTrailerAction,
                w => w.Load.ContainerType == ContainerType.None || w.Load.ContainerType == ContainerType.Quantity);
            this.AssignBrokerLoadCommand = new Command(nameof(AssignBrokerLoadCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.AssignBrokerLoadAction,
                extraRoles: new[] { RoleName.Agent });

            this.AttachCheckCommand = new Command(nameof(AttachCheckCommand), this.dc?.DispatchBoardType, myRole, RoleName.Accounting, 
                this.da.AttachCheckAction, w => w.Load.CheckFile == null, 
                this.da.MultiAttachCheckAction, wList => wList.All(w => w.Load.CheckFile == null));
            this.AttachConfirmationCommand = new Command(nameof(AttachConfirmationCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.AttachConfirmationAction,
                w => w.Load.ConfirmationFile == null);
            this.AttachInvoiceCommand = new Command(nameof(AttachInvoiceCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.AttachInvoiceAction,
                w => w.Load.InvoiceFileView == null);
            this.AttachPhotoCommand = new Command(nameof(AttachPhotoCommand), this.dc?.DispatchBoardType, myRole, RoleName.Warehouse, this.da.AttachPhotoAction,
                w => w.Load.PhotoFileView == null);
            this.AttachBOLCommand = new Command(nameof(AttachBOLCommand), this.dc?.DispatchBoardType, myRole, RoleName.Warehouse, this.da.AttachBOLAction,
                w => w.Load.BOLFileView == null);
            this.AttachPODCommand = new Command(nameof(AttachPODCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.AttachPODAction,
                w => w.Load.PODFileView == null);
            this.ChangeLocationCommand = new Command(nameof(ChangeLocationCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.ChangeLocationAction);
            this.CreateBOLCommand = new Command(nameof(CreateBOLCommand), this.dc?.DispatchBoardType, myRole, RoleName.Warehouse, this.da.CreateBOLAction,
                w => w.Load.ConfirmationFile != null && w.Load.BOLFileView == null, extraRoles: new[] { RoleName.Agent });
            this.IssuesCommand = new Command(nameof(IssuesCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.IssuesAction,
                w => w.Load.Status == LoadStatus.Billed || w.Load.Status == LoadStatus.Delivered);
            this.BondCommand = new Command(nameof(BondCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.BondAction,
                   w => w.Load.Status == LoadStatus.Issues || w.Load.Status == LoadStatus.Billed || w.Load.Status == LoadStatus.Delivered);
            this.CreateConfirmationCommand = new Command(nameof(CreateConfirmationCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.CreateConfirmationAction,
                w => w.Load.ParentId == null && w.Load.DatCompanyId != null && w.Load.ConfirmationFile == null, extraRoles: new[] { RoleName.Agent });
            this.CreateInvoiceCommand = new Command(nameof(CreateInvoiceCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.CreateInvoiceAction,
                w => w.Load.InvoiceFileView == null && w.Load.ParentId == null);
            this.DeleteBOLCommand = new Command(nameof(DeleteBOLCommand), this.dc?.DispatchBoardType, myRole, RoleName.Warehouse, this.da.DeleteBOLAction,
                w => w.Load.BOLFileView != null);
            this.DeletePODCommand = new Command(nameof(DeletePODCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.DeletePODAction,
                w => w.Load.PODFileView != null);
            this.DeleteConfirmationCommand = new Command(nameof(DeleteConfirmationCommand), this.dc?.DispatchBoardType, myRole, RoleName.Owner, this.da.DeleteConfirmationAction,
                w => w.Load.ConfirmationFile != null);
            this.DeletePhotoCommand = new Command(nameof(DeletePhotoCommand), this.dc?.DispatchBoardType, myRole, RoleName.Warehouse, this.da.DeletePhotoAction,
                w => w.Load.PhotoFileView != null);
            this.DeleteLoadCommand = new Command(nameof(DeleteLoadCommand), this.dc?.DispatchBoardType, myRole, RoleName.Owner, this.da.DeleteLoadAction,
                w => true, this.da.DeleteLoadsAction, w => true);
            this.EditCarrierCommand = new Command(nameof(EditCarrierCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.EditCarrierAction);
            this.EditDatDriverCommand = new Command(nameof(EditDatDriverCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.EditDatDriverAction,
                w => w.Load.DatCompanyId != null && w.Load.DatDriverId != null);
            this.EditComments1Command = new Command(nameof(EditComments1Command), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.EditComments1Action,
                extraRoles: new[] { RoleName.Agent });
            this.EditComments2Command = new Command(nameof(EditComments2Command), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.EditComments2Action,
                extraRoles: new[] { RoleName.Agent });
            this.EditConsolidationCommand = new Command(nameof(EditConsolidationCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.EditConsolidationAction,
                extraRoles: new[] { RoleName.Agent });
            this.EditConfirmationCommand = new Command(nameof(EditConfirmationCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.EditConfirmationAction,
                w => w.Load.DatCompanyId != null && w.Load.ConfirmationFile != null, extraRoles: new[] { RoleName.Agent });
            this.EditExpensesCommand = new Command(nameof(EditExpensesCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.EditExpensesAction,
                extraRoles: new[] { RoleName.Agent });
            this.EditGainsCommand = new Command(nameof(EditGainsCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.EditGainsAction,
                extraRoles: new[] { RoleName.Agent });
            this.EditInvoiceCommand = new Command(nameof(EditInvoiceCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.CreateInvoiceAction,
                w => w.Load.InvoiceFileView != null);
            this.EditLoadCommand = new Command(nameof(EditLoadCommand), this.dc?.DispatchBoardType, myRole, RoleName.Agent, w => this.da.EditLoadAction(w));
            this.EditLineHaulCommand = new Command(nameof(EditLineHaulCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.EditLineHaulAction,
                extraRoles: new[] { RoleName.Agent });
            this.MoveToAccountingCommand = new Command(nameof(MoveToAccountingCommand), this.dc?.DispatchBoardType, myRole, RoleName.Warehouse, this.da.MoveToAccountingAction);
            this.MoveToAccountingAsDeliveredCommand = new Command(nameof(MoveToAccountingAsDeliveredCommand), this.dc?.DispatchBoardType, myRole, RoleName.Warehouse, this.da.MoveToAccountingAsDeliveredAction,
                w => w.Load.Status == LoadStatus.Delivered || w.Load.Status == LoadStatus.Billed);
            this.MoveToAccountingTNUCommand = new Command(nameof(MoveToAccountingTNUCommand), this.dc?.DispatchBoardType, myRole, RoleName.Warehouse, this.da.MoveToAccountingTNUAction);
            this.MoveToTrailerCommand = new Command(nameof(MoveToTrailerCommand), this.dc?.DispatchBoardType, myRole, RoleName.Warehouse, this.da.AssignTrailerAction,
                w => w.Load.ShipmentId == null && w.Trailer?.YardId == null && (w.Load.ContainerType == ContainerType.None || w.Load.ContainerType == ContainerType.Quantity));
            this.SetDestinationWarehouseCommand = new Command(nameof(SetDestinationWarehouseCommand), this.dc?.DispatchBoardType, myRole, RoleName.Warehouse, this.da.SetDestinationWarehouseAction,
                w => w.Load.ShipmentId == null);
            this.MoveToWarehouseCommand = new Command(nameof(MoveToWarehouseCommand), this.dc?.DispatchBoardType, myRole, RoleName.Warehouse, this.da.MoveToWarehouseAction,
                w => w.Load.ShipmentId == null && (w.Load.ContainerType == ContainerType.None || w.Load.ContainerType == ContainerType.Quantity));
            this.MoveToYardCommand = new Command(nameof(MoveToYardCommand), this.dc?.DispatchBoardType, myRole, RoleName.Warehouse, this.da.MoveToYardAction,
                w => w.Load.ShipmentId == null && w.Trailer != null && (w.Load.ContainerType == ContainerType.None || w.Load.ContainerType == ContainerType.Quantity));
            this.OpenBOLCommand = new Command(nameof(OpenBOLCommand), this.dc?.DispatchBoardType, myRole, RoleName.Warehouse, this.da.OpenBOLAction,
                w => w.Load.BOLFileView != null, extraRoles: new[] { RoleName.Agent }, checkBoard: false);
            this.OpenPODCommand = new Command(nameof(OpenPODCommand), this.dc?.DispatchBoardType, myRole, RoleName.Agent, this.da.OpenPODAction,
                w => w.Load.PODFileView != null, checkBoard: false);
            this.OpenConfirmationCommand = new Command(nameof(OpenConfirmationCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.OpenConfirmationAction,
                w => w.Load.ConfirmationFile != null, checkBoard: false);
            this.OpenInvoiceCommand = new Command(nameof(OpenInvoiceCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.OpenInvoiceAction,
                w => w.Load.InvoiceFileView != null, checkBoard: false);
            this.OpenPhotoCommand = new Command(nameof(OpenPhotoCommand), this.dc?.DispatchBoardType, myRole, RoleName.Agent, this.da.OpenPhotoAction,
                w => w.Load.PhotoFileView != null, checkBoard: false);
            this.OpenCheckCommand = new Command(nameof(OpenCheckCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.OpenCheckAction,
                w => w.Load.CheckFile != null, checkBoard: false);
            this.OpenTrailerSchemeCommand = new Command(nameof(OpenTrailerSchemeCommand), this.dc?.DispatchBoardType, myRole, RoleName.Warehouse, this.da.OpenTrailerSchemeAction,
                w => w.Trailer?.SchemeFile != null, checkBoard: false);
            this.OpenPaperworkCommand = new Command(nameof(OpenPaperworkCommand), this.dc?.DispatchBoardType, myRole, RoleName.Warehouse, this.da.OpenPaperworkAction,
                w => w.Load.PaperworkFileView != null, checkBoard: false);
            this.OpenTrailerCommand = new Command(nameof(OpenTrailerCommand), this.dc?.DispatchBoardType, myRole, RoleName.Warehouse, this.da.OpenTrailerAction,
                w => w.Trailer != null, checkBoard: false);
            this.OpenWebSetupPacketCommand = new Command(nameof(OpenWebSetupPacketCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.OpenWebSetupPacketAction, checkBoard: false);
            this.PaidCommand = new Command(nameof(PaidCommand), this.dc?.DispatchBoardType, myRole, RoleName.Accounting, 
                this.da.PaidAction, w => true, this.da.MultiPaidAction, wList =>  true);
            this.UnpaidCommand = new Command(nameof(UnpaidCommand), this.dc?.DispatchBoardType, myRole, RoleName.Accounting, 
                this.da.UnpaidAction, w => true, this.da.MultiUnpaidAction, wList => true);
            this.ResendConfirmationCommand = new Command(nameof(ResendConfirmationCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.SendConfirmationAction,
                w => w.Load.DatCompanyId != null && w.Load.ConfirmationFile != null && w.Load.EmailConfirmationSentDate != null, extraRoles: new[] { RoleName.Agent });
            this.ResendInvoiceCommand = new Command(nameof(ResendInvoiceCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.SendInvoiceAction,
                w => w.Load.InvoiceFileView != null && w.Load.EmailInvoiceSentDateView != null && w.Load.ParentId == null);
            this.SendConfirmationCommand = new Command(nameof(SendConfirmationCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.SendConfirmationAction,
                w => w.Load.DatCompanyId != null && w.Load.ConfirmationFile != null && w.Load.EmailConfirmationSentDate == null, extraRoles: new[] { RoleName.Agent });
            this.SendInvoiceCommand = new Command(nameof(SendInvoiceCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.SendInvoiceAction,
                w => w.Load.InvoiceFileView != null && w.Load.EmailInvoiceSentDateView == null && w.Load.ParentId == null);
            this.CopySummaryCommand = new Command(nameof(CopySummaryCommand), this.dc?.DispatchBoardType, myRole, RoleName.User, this.da.CopySummaryAction);
            this.ShowTripCommand = new Command(nameof(ShowTripCommand), this.dc?.DispatchBoardType, myRole, RoleName.Agent, this.da.ShowTripAction);
            this.ShowRatesCommand = new Command(nameof(ShowRatesCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.ShowRatesAction);
            this.PreviewImagesCommand = new Command(nameof(PreviewImagesCommand), this.dc?.DispatchBoardType, myRole, RoleName.User, this.da.PreviewImagesAction);
            this.UnassignCommand = new Command(nameof(UnassignCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.UnassignAction);
            this.UndoCommand = new Command(nameof(UndoCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.UndoAction);
            this.ViewHistoryLocationsCommand = new Command(nameof(ViewHistoryLocationsCommand), this.dc?.DispatchBoardType, myRole, RoleName.Agent, this.da.ViewHistoryLocationsAction);
            this.ViewHistoryChangesCommand = new Command(nameof(ViewHistoryChangesCommand), this.dc?.DispatchBoardType, myRole, RoleName.Warehouse, this.da.ViewHistoryChangesAction);
            this.EnableCarrierViewTrackerCommand = new Command(nameof(EnableCarrierViewTrackerCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.EnableCarrierViewTrackerAction,
                w => w.ActualCompany?.CarrierViewToken != null && w.Load.TrackerId == null);
            this.DisableCarrierViewTrackerCommand = new Command(nameof(DisableCarrierViewTrackerCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.DisableCarrierViewTrackerAction,
                w => w.ActualCompany?.CarrierViewToken != null && w.Load.TrackerId != null);
            this.SyncCarrierViewTrackerCommand = new Command(nameof(SyncCarrierViewTrackerCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.SyncCarrierViewTrackerAction,
                w => w.ActualCompany?.CarrierViewToken != null && w.Load.TrackerId != null);
            this.GoToLinkedWrapperCommand = new Command(nameof(GoToLinkedWrapperCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher, this.da.GoToLinkedWrapperAction,
                w => w.LinkedWrapperCount == 1);
            this.ParseBrokerConfirmationCommand = new Command(nameof(ParseBrokerConfirmationCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher,
                (w) => this.da.ParseConfirmationAction(DispatchBoardType.Broker));
            this.ParseCarrierConfirmationCommand = new Command(nameof(ParseCarrierConfirmationCommand), this.dc?.DispatchBoardType, myRole, RoleName.Dispatcher,
                (w) => this.da.ParseConfirmationAction(DispatchBoardType.Carrier));
        }

        #endregion [ .ctor ]

        #region [ Public ]

        public void OnCanExecuteChanged() {
            foreach (Command command in this.GetType().GetProperties().Where(e => e.PropertyType == typeof(Command)).Select(e => e.GetValue(this))) {
                command?.OnCanExecuteChanged();
            }
        }

        #endregion [ Public ]
    }
}