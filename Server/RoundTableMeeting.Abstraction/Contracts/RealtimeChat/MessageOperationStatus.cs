namespace RoundTableMeeting.Abstraction.Contracts.RealtimeChat;

public enum MessageOperationStatus { Created, Replayed, Success, SubmissionMismatch, MeetingNotFound, MeetingDeleting, MeetingDeleted, Unauthenticated, ValidationFailed, Conflict, MembershipLeft, MessageNotFound, RecipientUnavailable, ReplyScopeMismatch, AttachmentUnavailable, DiscussionEnded, ReplyReferenceRequired }
