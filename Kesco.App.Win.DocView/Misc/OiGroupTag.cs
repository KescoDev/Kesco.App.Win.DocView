namespace Kesco.App.Win.DocView.Misc
{
	internal class OiGroupTag
	{
		public string OiGroup { get; set; }
		public bool IsFromCurrentPage { get; set; }
		public static char PageChar => (char)0x2022;
		public static char FullImageChar => ' ';
		public char CurrentChar => IsFromCurrentPage ? PageChar : FullImageChar;
		public string Text => $"{CurrentChar}{OiGroup}"; 
	}
}