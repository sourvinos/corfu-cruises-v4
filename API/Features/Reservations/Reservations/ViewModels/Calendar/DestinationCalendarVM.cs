namespace API.Features.Reservations.Reservations {

    public class DestinationCalendarVM {

        public int Id { get; set; }
        public string Description { get; set; }
        public string Abbreviation { get; set; }
        public bool HasSchedule { get; set; }
        public int Pax { get; set; }

    }

}