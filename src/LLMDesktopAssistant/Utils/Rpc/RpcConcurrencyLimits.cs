namespace LLMDesktopAssistant.Utils.Rpc
{
	/// <summary>
	/// How much of a connection's traffic may be in flight at once, in each direction.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Zero means no limit, and zero is the default in both directions: a connection accepts as many
	/// inbound messages and starts as many outbound ones as its callers produce.
	/// </para>
	/// <para>
	/// An inbound limit above zero is what buys arrival order back: a handler is entered only after a
	/// slot is free, so <c>1</c> answers strictly in order. Without a limit two inbound messages may
	/// complete, and be answered, in either order.
	/// </para>
	/// </remarks>
	public readonly record struct RpcConcurrencyLimits
	{
		/// <summary>
		/// Initializes the pair of limits.
		/// </summary>
		/// <param name="inbound">How many inbound handlers may run at once; <c>0</c> for no limit.</param>
		/// <param name="outbound">How many outbound messages may be in flight at once; <c>0</c> for no limit.</param>
		/// <exception cref="ArgumentOutOfRangeException">Either limit is negative.</exception>
		public RpcConcurrencyLimits(int inbound = 0, int outbound = 0)
		{
			ArgumentOutOfRangeException.ThrowIfNegative(inbound);
			ArgumentOutOfRangeException.ThrowIfNegative(outbound);

			Inbound = inbound;
			Outbound = outbound;
		}

		/// <summary>
		/// Gets how many inbound handlers may run at once, or <c>0</c> for no limit.
		/// </summary>
		public int Inbound { get; }

		/// <summary>
		/// Gets how many outbound messages may be in flight at once, or <c>0</c> for no limit.
		/// </summary>
		public int Outbound { get; }
	}
}
