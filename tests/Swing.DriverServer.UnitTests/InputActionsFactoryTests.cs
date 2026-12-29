using System;
using System.Linq;
using System.Text.Json;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using Swing.DriverServer.Domain;
using Swing.DriverServer.Models;

namespace Swing.DriverServer.UnitTests;

[TestClass]
[OSCondition(OperatingSystems.Windows)]
[TestCategory("UnitTest")]
public class InputActionsFactoryTests
{
    // Reads requests the way the web server does.
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [TestMethod(DisplayName = "Verify that the sources act together tick by tick, and that the longest pause counts.")]
    public void NewStepsTickTest()
    {
        // Arrange: hold a key during a click. The first tick has two pauses.
        const string json = """
            {
                "actions": [
                    {
                        "type": "key",
                        "actions": [
                            {
                                "type": "pause",
                                "duration": 20
                            },
                            {
                                "type": "keyDown",
                                "value": "a"
                            }
                        ]
                    },
                    {
                        "type": "none",
                        "actions": [
                            {
                                "type": "pause",
                                "duration": 50
                            }
                        ]
                    },
                    {
                        "type": "pointer",
                        "actions": [
                            {
                                "type": "pointerMove",
                                "x": 1.6,
                                "y": 2
                            },
                            {
                                "type": "pointerDown",
                                "button": 2
                            },
                            {
                                "type": "pointerUp",
                                "button": 2
                            }
                        ]
                    }
                ]
            }
            """;

        // Act: create the steps.
        var ticks = InputActionsFactory.NewSteps(JsonSerializer.Deserialize<ActionsModel>(
            json,
            JsonOptions
        ));

        // Assert: the movement comes first, then the key and the button together.
        string[] types = [.. ticks.Select(i => string.Join('+', i.Steps.Select(s => s["type"])))];
        string[] expected =
        [
            "pointerMove",
            "keyDown+pointerDown",
            "pointerUp"
        ];
        Assert.AreSequenceEqual(expected, types);
        Assert.AreEqual(TimeSpan.FromMilliseconds(50), ticks[0].Pause);
        Assert.AreEqual(TimeSpan.Zero, ticks[1].Pause);
        Assert.AreEqual(2, ticks[0].Steps[0]["x"]);
        Assert.AreEqual("viewport", ticks[0].Steps[0]["origin"]);
        Assert.AreEqual(3, ticks[1].Steps[1]["button"]);
    }

    [TestMethod(DisplayName = "Verify that a malformed or unsupported action is refused with the right error.")]
    #region *** Data Set ***
    [DataRow("""{}""", WebDriverErrorCodes.InvalidArgument)]
    [DataRow(
        """
        {
            "actions": [
                {
                    "type": "key"
                }
            ]
        }
        """,
        WebDriverErrorCodes.InvalidArgument
    )]
    [DataRow(
        """
        {
            "actions": [
                {
                    "type": "key",
                    "actions": [
                        null
                    ]
                }
            ]
        }
        """,
        WebDriverErrorCodes.InvalidArgument
    )]
    [DataRow(
        """
        {
            "actions": [
                {
                    "type": "key",
                    "actions": [
                        {
                            "type": "scroll"
                        }
                    ]
                }
            ]
        }
        """,
        WebDriverErrorCodes.InvalidArgument
    )]
    [DataRow(
        """
        {
            "actions": [
                {
                    "type": "key",
                    "actions": [
                        {
                            "type": "keyDown",
                            "value": "ab"
                        }
                    ]
                }
            ]
        }
        """,
        WebDriverErrorCodes.InvalidArgument
    )]
    [DataRow(
        """
        {
            "actions": [
                {
                    "type": "key",
                    "actions": [
                        {
                            "type": "keyDown",
                            "value": "\uE040"
                        }
                    ]
                }
            ]
        }
        """,
        WebDriverErrorCodes.UnsupportedOperation
    )]
    [DataRow(
        """
        {
            "actions": [
                {
                    "type": "none",
                    "actions": [
                        {
                            "type": "pause",
                            "duration": -1
                        }
                    ]
                }
            ]
        }
        """,
        WebDriverErrorCodes.InvalidArgument
    )]
    [DataRow(
        """
        {
            "actions": [
                {
                    "type": "pointer",
                    "actions": [
                        {
                            "type": "pointerDown",
                            "button": 3
                        }
                    ]
                }
            ]
        }
        """,
        WebDriverErrorCodes.UnsupportedOperation
    )]
    [DataRow(
        """
        {
            "actions": [
                {
                    "type": "pointer",
                    "actions": [
                        {
                            "type": "pointerMove",
                            "origin": "page"
                        }
                    ]
                }
            ]
        }
        """,
        WebDriverErrorCodes.InvalidArgument
    )]
    [DataRow(
        """
        {
            "actions": [
                {
                    "type": "pointer",
                    "parameters": {
                        "pointerType": "touch"
                    },
                    "actions": [
                        {
                            "type": "pointerDown"
                        }
                    ]
                }
            ]
        }
        """,
        WebDriverErrorCodes.UnsupportedOperation
    )]
    #endregion
    public void NewStepsInvalidTest(string json, string expected)
    {
        // Arrange: read the request.
        var model = JsonSerializer.Deserialize<ActionsModel>(json, JsonOptions);

        // Act: create the steps.
        var exception = Assert.ThrowsExactly<SwingDriverException>(() => InputActionsFactory.NewSteps(model));

        // Assert: the client can tell a mistake from a missing feature.
        Assert.AreEqual(expected, exception.Error);
    }
}
