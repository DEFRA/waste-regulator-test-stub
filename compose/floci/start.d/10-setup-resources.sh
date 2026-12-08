#!/bin/bash
set -euo pipefail

topic_arn="$(aws sns create-topic --name waste_regulator_case_management_completion_events --query TopicArn --output text)"

dead_letter_queue_url="$(aws sqs create-queue --queue-name waste_regulator_test_stub_completion_events_queue-deadletter --query QueueUrl --output text)"
dead_letter_queue_arn="$(aws sqs get-queue-attributes --queue-url "$dead_letter_queue_url" --attribute-names QueueArn --query Attributes.QueueArn --output text)"

queue_url="$(aws sqs create-queue --queue-name waste_regulator_test_stub_completion_events_queue --query QueueUrl --output text)"
queue_arn="$(aws sqs get-queue-attributes --queue-url "$queue_url" --attribute-names QueueArn --query Attributes.QueueArn --output text)"

cat > /tmp/queue-attributes.json <<EOF
{
  "Policy": "{\"Version\":\"2012-10-17\",\"Statement\":[{\"Effect\":\"Allow\",\"Principal\":\"*\",\"Action\":\"sqs:SendMessage\",\"Resource\":\"$queue_arn\",\"Condition\":{\"ArnEquals\":{\"aws:SourceArn\":\"$topic_arn\"}}}]}",
  "RedrivePolicy": "{\"deadLetterTargetArn\":\"$dead_letter_queue_arn\",\"maxReceiveCount\":\"3\"}"
}
EOF
aws sqs set-queue-attributes --queue-url "$queue_url" --attributes file:///tmp/queue-attributes.json

aws sns subscribe \
    --topic-arn "$topic_arn" \
    --protocol sqs \
    --notification-endpoint "$queue_arn" \
    --attributes RawMessageDelivery=true
