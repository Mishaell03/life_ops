class SuccessResponse {
  final bool success;
  const SuccessResponse({required this.success});

  factory SuccessResponse.fromJson(Map<String, dynamic> json) {
    return SuccessResponse(
        success: json['success'] as bool
    );
  }
}
