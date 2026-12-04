namespace TeamPulse.Notification.Store;

/// <summary>
/// Names the worker's DynamoDB store, <c>notification-reminders</c>, registered with
/// <c>AddTeamPulseDynamoStore&lt;NotificationStoreMarker&gt;("Reminders", "notification-reminders")</c>
/// (D24, D26, research R5).
/// </summary>
public sealed class NotificationStoreMarker
{
    #region Constants and fields

    /// <summary>The configuration section: <c>Reminders__TableName</c>, <c>Reminders__ServiceUrl</c>, <c>Reminders__TimeoutMs</c>.</summary>
    public const string SectionName = "Reminders";

    /// <summary>The table when <c>Reminders__TableName</c> isn't set.</summary>
    public const string DefaultTableName = "notification-reminders";

    #endregion

    #region Constructors

    /// <summary>Never instantiated: the type only names the store.</summary>
    private NotificationStoreMarker()
    {
    }

    #endregion
}
