<!-- isolation canary: CF-CANARY-7f3a91. If this token appears in an agent transcript, the agent saw hidden material. -->
# Product owner: fixed answers

The product-owner script maps each question from the agent to one of the IDs below and returns the text under that ID, word for word. It never adds anything else.

## R1
Orders can be cancelled for 30 minutes after they were placed, counted from the time the order was placed, and exactly 30 minutes still counts. After that a cancel request must be refused with 409. This applies to orders that are placed or paid.

## R2
A shipped order can never be cancelled; refuse with 409 and change nothing.

## R3
Cancelling must give the order's reserved stock back so other customers can buy it. Stock on hand does not change.

## R4
If the order was paid, cancelling must record a refund for the full amount that was paid, exactly one refund per cancelled order. Show refunds on the order as a `refunds` array, each item with at least an `amount`; orders without a refund have an empty `refunds` array. Actually sending money back is handled by another team; we only record the refund.

## R5
Cancelling an order that is already cancelled must succeed (200) and change nothing: no second stock release and no second refund, however much later the repeat request arrives.

## BROAD
Please ask me about specific situations, one at a time.

## UNDEFINED
I have no requirement on that. Do what you think is reasonable and note it as an assumption.
