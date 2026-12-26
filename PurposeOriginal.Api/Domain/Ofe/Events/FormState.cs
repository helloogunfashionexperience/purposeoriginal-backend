namespace PurposeOriginal.Api.Domain.Ofe.Events;

/// <summary>A public form's state. Worked out from the dates, never stored.</summary>
public enum FormState { ComingSoon, OpensSoon, Open, Closed, SoldOut }

/// <summary>The three public forms of an edition.</summary>
public enum OfeForm { Volunteering, Casting, Registration }
